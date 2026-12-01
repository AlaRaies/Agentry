using Agentry.Runtime.Configuration;
using Agentry.Runtime.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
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
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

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
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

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
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);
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
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);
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
    public async Task RunCheckAsync_ShouldReportFailingTests_WhenTheWorkspaceWasNeverRestored()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        var project = Path.Combine(fixture.Workspace.Path, "tests", "Failing.Tests");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(fixture.Workspace.Path, "Agentry.slnx"),
            """<Solution><Project Path="tests/Failing.Tests/Failing.Tests.csproj" /></Solution>""");
        await File.WriteAllTextAsync(Path.Combine(project, "Failing.Tests.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="MSTest" Version="4.2.3" /></ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(project, "FailingTests.cs"), """
            [Microsoft.VisualStudio.TestTools.UnitTesting.TestClass]
            public sealed class FailingTests
            {
                [Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
                public void Check_ShouldFail_WhenRun() => Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail();
            }
            """);
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

        // Act
        var result = await tools.RunCheckAsync("test");

        // Assert
        var exitCode = System.Text.Json.JsonSerializer.SerializeToElement(result).GetProperty("ExitCode").GetInt32();
        Assert.AreNotEqual(0, exitCode);
    }

    [TestMethod]
    public async Task RunCheckAsync_ShouldRejectShellInput_WhenTheCheckIsNotAllowlisted()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

        // Act
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => tools.RunCheckAsync("build; git checkout main"));

        // Assert
        var branch = await fixture.Commands.RunAsync("git", ["branch", "--show-current"],
            fixture.Workspace.Path, CancellationToken.None);
        Assert.AreEqual("main", branch.Output.Trim());
    }

    [TestMethod]
    public async Task WriteReviewReportAsync_ShouldSaveTheReportWithAHostHeader_WhenTheValidatorWritesIt()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

        // Act
        var reference = await tools.WriteReviewReportAsync("Verdict: approved.");
        var firstTake = tools.TakeReviewReports();
        var secondTake = tools.TakeReviewReports();

        // Assert
        var report = await File.ReadAllTextAsync(Path.Combine(fixture.Workspace.EvidencePath, reference));
        StringAssert.StartsWith(report, "<!-- Host-generated header");
        StringAssert.Contains(report, "Base commit: HEAD");
        StringAssert.EndsWith(report, "Verdict: approved.");
        CollectionAssert.AreEqual(new[] { reference }, firstTake.ToArray());
        Assert.AreEqual(0, secondTake.Count);
    }

    [TestMethod]
    public async Task ForRole_ShouldGiveOnlyTheValidatorTheReviewReportTool_WhenToolsAreAssigned()
    {
        // Arrange
        using var fixture = await WorkspaceFixture.CreateAsync();
        using var tools = new WorkspaceTools(fixture.Workspace, fixture.Commands, NullLogger<WorkspaceTools>.Instance);

        // Act
        var validatorTools = tools.ForRole("validate").Select(tool => tool.Name).ToArray();
        var developerTools = tools.ForRole("develop").Select(tool => tool.Name).ToArray();

        // Assert
        CollectionAssert.Contains(validatorTools, "workspace_write_review_report");
        CollectionAssert.DoesNotContain(validatorTools, "workspace_write_file");
        CollectionAssert.DoesNotContain(developerTools, "workspace_write_review_report");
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
