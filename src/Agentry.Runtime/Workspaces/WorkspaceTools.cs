using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Workspaces;

public sealed class WorkspaceTools(GitWorkspace workspace, ProcessRunner commands) : IDisposable
{
    private int _calls;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, CommandResult> _reports = new(StringComparer.Ordinal);

    public IReadOnlyList<AIFunction> ForRole(string role)
    {
        if (role is not ("develop" or "test" or "validate"))
        {
            throw new ArgumentException("Unknown coding role.", nameof(role));
        }

        var tools = new List<AIFunction>
        {
            AIFunctionFactory.Create(ListFilesAsync, "workspace_list_files"),
            AIFunctionFactory.Create(ReadFileAsync, "workspace_read_file"),
            AIFunctionFactory.Create(DiffAsync, "workspace_diff"),
            AIFunctionFactory.Create(RunCheckAsync, "workspace_run_check"),
            AIFunctionFactory.Create(ReadCheckReportAsync, "workspace_read_check_report"),
        };

        if (role != "validate")
        {
            tools.Add(AIFunctionFactory.Create(
                (string path, string content, CancellationToken cancellationToken) =>
                    WriteFileAsync(role, path, content, cancellationToken),
                "workspace_write_file",
                "Write a UTF-8 file in the assigned worktree; tester writes are restricted to tests."));
        }

        return tools.AsReadOnly();
    }

    [Description("List at most 300 non-secret files in a relative workspace directory, excluding build output and links.")]
    public async Task<string[]> ListFilesAsync(string directory = ".", CancellationToken cancellationToken = default)
    {
        await EnterAsync(cancellationToken);

        try
        {
            var path = WorkspaceBoundary.Resolve(workspace.Path, directory);
            var files = new List<string>();
            var visitedEntries = 0;
            var pending = new Stack<string>();
            pending.Push(path);

            while (pending.TryPop(out var folder) && files.Count < 300 && visitedEntries < 1000)
            {
                foreach (var item in Directory.EnumerateFileSystemEntries(folder))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (files.Count == 300 || ++visitedEntries > 1000)
                    {
                        break;
                    }

                    var relative = Path.GetRelativePath(workspace.Path, item);

                    try
                    {
                        WorkspaceBoundary.Resolve(workspace.Path, relative);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        continue;
                    }

                    if (Directory.Exists(item))
                    {
                        pending.Push(item);
                    }
                    else
                    {
                        files.Add(relative);
                    }
                }
            }

            return files.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    [Description("Read a UTF-8 file up to 32768 bytes, relative to the assigned worktree.")]
    public async Task<string> ReadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        await EnterAsync(cancellationToken);

        try
        {
            var file = WorkspaceBoundary.Resolve(workspace.Path, path);

            await using var stream = File.OpenRead(file);
            var buffer = new byte[32769];
            var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);

            if (count > 32768)
            {
                throw new InvalidOperationException("Read a smaller file; this tool limits file size to 32768 bytes.");
            }

            using var reader = new StreamReader(new MemoryStream(buffer, 0, count), Encoding.UTF8);
            return await reader.ReadToEndAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> WriteFileAsync(
        string role, string path, string content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length > 32768 || role is not ("develop" or "test"))
        {
            throw new UnauthorizedAccessException("This write is not permitted.");
        }

        await EnterAsync(cancellationToken);

        try
        {
            var file = WorkspaceBoundary.Resolve(workspace.Path, path);
            var relative = Path.GetRelativePath(workspace.Path, file);

            if (role == "test" && !relative.StartsWith("tests" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("The tester may only write under tests.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)
                ?? throw new InvalidOperationException("The target has no parent directory."));
            await File.WriteAllTextAsync(file, content, cancellationToken);
            return relative;
        }
        finally
        {
            _gate.Release();
        }
    }

    [Description("Inspect the tracked diff against the pinned base commit. Untracked files are listed separately.")]
    public async Task<string> DiffAsync(CancellationToken cancellationToken = default)
    {
        await EnterAsync(cancellationToken);

        try
        {
            var diff = await commands.RunAsync("git", ["--no-pager", "diff", "--no-ext-diff", workspace.BaseCommit], workspace.Path, cancellationToken);
            var status = await commands.RunAsync("git", ["status", "--short"], workspace.Path, cancellationToken);
            return diff.Output + "\nStatus (including untracked files):\n" + status.Output;
        }
        finally
        {
            _gate.Release();
        }
    }

    [Description("Run one fixed .NET check: restore, build, test, or format. No shell text or extra arguments are accepted. Returns exit code, bounded output and a saved report reference.")]
    public async Task<object> RunCheckAsync(string check, CancellationToken cancellationToken = default)
    {
        string[] arguments = check switch
        {
            "restore" => ["restore", "Agentry.slnx", "--nologo"],
            "build" => ["build", "Agentry.slnx", "--no-restore", "--nologo"],
            "test" => ["test", "Agentry.slnx", "--no-restore", "--nologo"],
            "format" => ["format", "Agentry.slnx", "--verify-no-changes", "--no-restore"],
            _ => throw new ArgumentException("Choose restore, build, test or format.", nameof(check)),
        };
        await EnterAsync(cancellationToken);

        try
        {
            var result = await commands.RunAsync("dotnet", arguments, workspace.Path, cancellationToken);
            await RequireBranchAsync(cancellationToken);
            var report = $"{Guid.NewGuid():N}-{check}.txt";
            await File.WriteAllTextAsync(
                Path.Combine(workspace.EvidencePath, report),
                $"ExitCode: {result.ExitCode}\n{result.Output}\n{result.Error}", cancellationToken);
            _reports.Add(report, result);
            return new { result.ExitCode, result.Output, result.Error, ArtifactLink = report };
        }
        finally
        {
            _gate.Release();
        }
    }

    [Description("Read the actual bounded check result associated with a report reference from this run. An agent's summary is not check evidence.")]
    public async Task<CommandResult> ReadCheckReportAsync(string artifactLink, CancellationToken cancellationToken = default)
    {
        await EnterAsync(cancellationToken);

        try
        {
            return _reports.TryGetValue(artifactLink, out var report)
                ? report
                : throw new ArgumentException("No check report with that reference exists in this run.", nameof(artifactLink));
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnterAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _calls) > 100)
        {
            throw new InvalidOperationException("The run exhausted its workspace-tool call budget.");
        }

        await _gate.WaitAsync(cancellationToken);

        try
        {
            await RequireBranchAsync(cancellationToken);
        }
        catch
        {
            _gate.Release();
            throw;
        }
    }

    private async Task RequireBranchAsync(CancellationToken cancellationToken)
    {
        var branch = await commands.RunAsync("git", ["branch", "--show-current"], workspace.Path, cancellationToken);

        if (branch.ExitCode != 0 || !string.Equals(branch.Output.Trim(), workspace.Branch, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("The assigned worktree branch changed; further tool execution is blocked.");
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}
