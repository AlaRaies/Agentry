using Agentry.Runtime.Configuration;
using Agentry.Runtime.Workspaces;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class WorkspaceToolsTests
{
    [TestMethod]
    public async Task WriteFileAsync_ShouldRestrictTheTesterToTests_WhenTheRoleWritesFiles()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands);

        // Act
        await tools.WriteFileAsync("test", @"tests\regression.cs", "Controlled test content.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            tools.WriteFileAsync("test", @"src\implementation.cs", "Must not be written."));

        // Assert
        Assert.AreEqual("Controlled test content.",
            await File.ReadAllTextAsync(Path.Combine(fixture.Workspace.Path, "tests", "regression.cs")));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Workspace.Path, "src", "implementation.cs")));
    }

    [TestMethod]
    public async Task WriteFileAsync_ShouldDenyValidatorEdits_WhenTheReadOnlyRoleRequestsAWrite()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands);

        // Act
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            tools.WriteFileAsync("validate", "source.cs", "Must not be written."));

        // Assert
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Workspace.Path, "source.cs")));
    }

    [TestMethod]
    public async Task ReadFileAsync_ShouldBlockFurtherAccess_WhenTheAssignedBranchChanges()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands);
        await File.WriteAllTextAsync(Path.Combine(fixture.Workspace.Path, "source.cs"), "Controlled source.");
        var changed = await fixture.Commands.RunAsync("git",
            ["symbolic-ref", "HEAD", "refs/heads/another-branch"], fixture.Workspace.Path, CancellationToken.None);
        Assert.AreEqual(0, changed.ExitCode, changed.Error);

        // Act
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => tools.ReadFileAsync("source.cs"));

        // Assert
        Assert.AreEqual("Controlled source.",
            await File.ReadAllTextAsync(Path.Combine(fixture.Workspace.Path, "source.cs")));
    }

    [TestMethod]
    public async Task ReadCheckReportAsync_ShouldExposeActualCommandEvidence_WhenAnotherRoleReadsTheReport()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands);
        var result = await tools.RunCheckAsync("build");
        var json = System.Text.Json.JsonSerializer.SerializeToElement(result);
        var reference = json.GetProperty("ArtifactLink").GetString()
            ?? throw new AssertFailedException("The command did not return a report reference.");

        // Act
        var report = await tools.ReadCheckReportAsync(reference);

        // Assert
        Assert.AreNotEqual(0, report.ExitCode, "The fixture intentionally contains no solution.");
        StringAssert.Contains(report.Output + report.Error, "Agentry.slnx");
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Workspace.EvidencePath, reference)));
    }

    [TestMethod]
    public async Task RunCheckAsync_ShouldRejectShellInput_WhenTheCheckIsNotAllowlisted()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands);

        // Act
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => tools.RunCheckAsync("build; git checkout main"));

        // Assert
        var branch = await fixture.Commands.RunAsync("git", ["branch", "--show-current"],
            fixture.Workspace.Path, CancellationToken.None);
        Assert.AreEqual("main", branch.Output.Trim());
    }

    private sealed class WorkspaceFixture(string root, GitWorkspace workspace, ProcessRunner commands) : IDisposable
    {
        internal GitWorkspace Workspace { get; } = workspace;
        internal ProcessRunner Commands { get; } = commands;

        internal static async Task<WorkspaceFixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), $"agentry-tools-{Guid.NewGuid():N}");
            var repository = Path.Combine(root, "repository");
            var evidence = Path.Combine(root, "evidence");
            Directory.CreateDirectory(repository);
            Directory.CreateDirectory(evidence);
            var commands = new ProcessRunner(Options.Create(new RuntimeOptions()));

            try
            {
                var initialized = await commands.RunAsync("git", ["init", "--initial-branch", "main"],
                    repository, CancellationToken.None);
                Assert.AreEqual(0, initialized.ExitCode, initialized.Error);
                return new WorkspaceFixture(root, new GitWorkspace(repository, "main", "HEAD", evidence), commands);
            }
            catch
            {
                Directory.Delete(root, recursive: true);
                throw;
            }
        }

        public void Dispose()
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
