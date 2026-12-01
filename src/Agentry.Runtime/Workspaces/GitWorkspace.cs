using Agentry.Runtime.Configuration;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Workspaces;

public sealed record GitWorkspace(string Path, string Branch, string BaseCommit, string EvidencePath);

public sealed class GitWorkspaceFactory(ProcessRunner commands, IOptions<RuntimeOptions> options)
{
    public async Task<GitWorkspace> CreateAsync(Guid runId, CancellationToken cancellationToken)
    {
        var repository = System.IO.Path.GetFullPath(options.Value.RepositoryPath);
        var status = await commands.RunAsync("git", ["status", "--porcelain"], repository, cancellationToken);
        RequireSuccess(status);

        if (!string.IsNullOrWhiteSpace(status.Output))
        {
            throw new InvalidOperationException("Commit or isolate pending changes before starting a coding run.");
        }

        var head = await commands.RunAsync("git", ["rev-parse", "HEAD"], repository, cancellationToken);
        RequireSuccess(head);
        var dataPath = System.IO.Path.GetFullPath(options.Value.DataPath);
        Directory.CreateDirectory(dataPath);
        var worktrees = System.IO.Path.Combine(dataPath, "worktrees");
        var evidence = System.IO.Path.Combine(dataPath, "runs", runId.ToString("N"));
        Directory.CreateDirectory(worktrees);
        Directory.CreateDirectory(evidence);
        var workspace = System.IO.Path.Combine(worktrees, runId.ToString("N"));
        var branch = $"agentry/{runId:N}";
        var create = await commands.RunAsync(
            "git", ["worktree", "add", "-b", branch, workspace, head.Output.Trim()], repository, cancellationToken);
        RequireSuccess(create);

        return new GitWorkspace(workspace, branch, head.Output.Trim(), evidence);
    }

    private static void RequireSuccess(CommandResult result)
    {
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("The repository operation failed. Inspect its local configuration.");
        }
    }
}
