using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Agentry.Orchestration;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Workspaces;

public sealed class WorkspaceTools(GitWorkspace workspace, ProcessRunner commands, ILogger<WorkspaceTools> logger)
    : IDisposable
{
    private const int MaxReviewReportLength = 32768;
    private int _calls;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, CommandResult> _reports = new(StringComparer.Ordinal);
    private readonly List<string> _pendingReviewReports = [];

    private const int MaxWrittenFileLength = 32768;
    private const string TestsDirectory = "tests";

    /// <summary>
    /// Every host function of the run. Agent definitions declare which of them each agent may use.
    /// </summary>
    public IList<AIFunction> CreateFunctions()
    {
        AIFunction[] functions =
        [
            AIFunctionFactory.Create(ListFilesAsync, "workspace_list_files"),
            AIFunctionFactory.Create(ReadFileAsync, "workspace_read_file"),
            AIFunctionFactory.Create(DiffAsync, "workspace_diff"),
            AIFunctionFactory.Create(WriteFileAsync, "workspace_write_file"),
            AIFunctionFactory.Create(WriteTestFileAsync, "workspace_write_test_file"),
            AIFunctionFactory.Create(RunCheckAsync, "workspace_run_check"),
            AIFunctionFactory.Create(ReadCheckReportAsync, "workspace_read_check_report"),
            AIFunctionFactory.Create(WriteReviewReportAsync, "workspace_write_review_report"),
        ];

        return functions.Select(function => (AIFunction)new LoggedFunction(function, workspace.Branch, logger)).ToList();
    }

    [Description("Save your review report as markdown in the run evidence. The host prefixes the base commit " +
        "and the actual changed-file summary. Returns the report reference to include in artifactLinks.")]
    public async Task<string> WriteReviewReportAsync(string markdown, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(markdown);

        if (markdown.Length > MaxReviewReportLength)
        {
            throw new ArgumentException(
                $"Shorten the review report to at most {MaxReviewReportLength} characters.", nameof(markdown));
        }

        await EnterAsync(cancellationToken);

        try
        {
            var changes = await commands.RunAsync(
                "git", ["--no-pager", "diff", "--stat", workspace.BaseCommit], workspace.Path, cancellationToken);
            var status = await commands.RunAsync("git", ["status", "--short"], workspace.Path, cancellationToken);
            var header = $"""
                <!-- Host-generated header: not written by the reviewing agent. -->
                Base commit: {workspace.BaseCommit}
                Branch: {workspace.Branch}
                Tracked changes (git diff --stat, exit code {changes.ExitCode}):
                {changes.Output}{changes.Error}
                Working tree status (git status --short, exit code {status.ExitCode}):
                {status.Output}{status.Error}
                ---

                """;
            var report = $"{Guid.NewGuid():N}-review.md";
            await File.WriteAllTextAsync(
                Path.Combine(workspace.EvidencePath, report), header + markdown, cancellationToken);

            lock (_pendingReviewReports)
            {
                _pendingReviewReports.Add(report);
            }

            return report;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Rejects an approval that does not reference a review report written since the
    /// previous call, so each validator result is backed by its own invocation's report.
    /// </summary>
    public StepResult RequireReviewReport(StepResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        string[] writtenReports;

        lock (_pendingReviewReports)
        {
            writtenReports = _pendingReviewReports.ToArray();
            _pendingReviewReports.Clear();
        }

        if (result.Outcome != StepOutcome.Completed ||
            result.ArtifactLinks.Any(link => writtenReports.Contains(link, StringComparer.Ordinal)))
        {
            return result;
        }

        throw new InvalidOperationException(
            $"The validator approved without referencing a review report written in this invocation " +
            $"({writtenReports.Length} written, {result.ArtifactLinks.Count} artifact links returned).");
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

    [Description("Write a UTF-8 file of at most 32768 characters, relative to the assigned worktree. Returns the written path.")]
    public Task<string> WriteFileAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        return WriteAsync(path, content, requiredDirectory: null, cancellationToken);
    }

    [Description("Write a UTF-8 test file of at most 32768 characters under the tests directory of the assigned worktree. Returns the written path.")]
    public Task<string> WriteTestFileAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        return WriteAsync(path, content, TestsDirectory, cancellationToken);
    }

    private async Task<string> WriteAsync(
        string path, string content, string? requiredDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length > MaxWrittenFileLength)
        {
            throw new ArgumentException(
                $"Write at most {MaxWrittenFileLength} characters per file.", nameof(content));
        }

        await EnterAsync(cancellationToken);

        try
        {
            var file = WorkspaceBoundary.Resolve(workspace.Path, path);
            var relative = Path.GetRelativePath(workspace.Path, file);

            if (requiredDirectory is not null &&
                !relative.StartsWith(requiredDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException($"This tool may only write under {requiredDirectory}.");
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
            "build" => ["build", "Agentry.slnx", "--nologo"],
            "test" => ["test", "Agentry.slnx", "--nologo"],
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
            logger.LogInformation(
                "Workspace check {Check} exited with {ExitCode}; report {Report}", check, result.ExitCode, report);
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

    // Records which function ran on which branch, how long it took and whether it failed.
    // Arguments and results are never logged because they contain repository content.
    private sealed class LoggedFunction(AIFunction inner, string branch, ILogger logger) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            var started = Stopwatch.GetTimestamp();

            try
            {
                var result = await base.InvokeCoreAsync(arguments, cancellationToken);
                logger.LogInformation("Workspace function {Function} on {Branch} completed in {DurationMs} ms",
                    Name, branch, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                return result;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Workspace function {Function} on {Branch} failed after {DurationMs} ms",
                    Name, branch, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                throw;
            }
        }
    }
}
