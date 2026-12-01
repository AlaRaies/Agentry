using System.Runtime.InteropServices;
using Agentry.Orchestration.Agents;
using Agentry.Runtime.Execution;
using Agentry.Runtime.Workspaces;
using GitHub.Copilot;
using GitHub.Copilot.Rpc;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class CopilotWorkflowExecutorTests
{
    [TestMethod]
    public void ReadBoundedResult_ShouldParseFinalMessage_WhenAgentNarratesBeforeAnswering()
    {
        // Arrange
        var response = new Microsoft.Agents.AI.AgentResponse(
        [
            new ChatMessage(ChatRole.Assistant, "I'll inspect the workspace first."),
            new ChatMessage(ChatRole.Assistant, """{"message":"Catalog added.","outcome":"Completed","artifactLinks":[]}"""),
        ]);

        // Act
        var result = CopilotWorkflowExecutor.ReadBoundedResult(response);

        // Assert
        Assert.AreEqual("Catalog added.", result.Message);
        Assert.AreEqual(Agentry.Orchestration.StepOutcome.Completed, result.Outcome);
    }

    [TestMethod]
    public void RequireReviewReport_ShouldRejectApproval_WhenNoReportFromThisInvocationIsReferenced()
    {
        // Arrange
        var result = new Agentry.Orchestration.StepResult(
            "Approved.", Agentry.Orchestration.StepOutcome.Completed, ["old-review.md"]);

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            CopilotWorkflowExecutor.RequireReviewReport(result, ["new-review.md"]));

        // Assert
        StringAssert.Contains(exception.Message, "without referencing a review report");
    }

    [TestMethod]
    public void RequireReviewReport_ShouldAcceptApproval_WhenTheWrittenReportIsReferenced()
    {
        // Arrange
        var result = new Agentry.Orchestration.StepResult(
            "Approved.", Agentry.Orchestration.StepOutcome.Completed, ["test-report.txt", "new-review.md"]);

        // Act
        var accepted = CopilotWorkflowExecutor.RequireReviewReport(result, ["new-review.md"]);

        // Assert
        Assert.AreSame(result, accepted);
    }

    [TestMethod]
    public void ReadBoundedResult_ShouldPreserveParseFailure_WhenFinalMessageIsNotJson()
    {
        // Arrange
        var response = new Microsoft.Agents.AI.AgentResponse(
            [new ChatMessage(ChatRole.Assistant, "I finished the work.")]);

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(
            () => CopilotWorkflowExecutor.ReadBoundedResult(response));

        // Assert
        Assert.IsInstanceOfType<System.Text.Json.JsonException>(exception.InnerException);
        StringAssert.Contains(exception.Message, "1 messages");
    }
    [TestMethod]
    [DoNotParallelize]
    public void CreateClientOptions_ShouldUseBundledRuntimeAndOmitTelemetry_WhenHostEnvironmentHasOverrides()
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = new GitWorkspace(root, "agentry/test", "base", root);
        var originalPath = Environment.GetEnvironmentVariable("COPILOT_CLI_PATH");
        var originalTelemetry = Environment.GetEnvironmentVariable("OTEL_INSTRUMENTATION_GENAI_CAPTURE_CONTENT");
        Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", Path.Combine(root, "unrelated-copilot"));
        Environment.SetEnvironmentVariable("OTEL_INSTRUMENTATION_GENAI_CAPTURE_CONTENT", "SPAN_ONLY");

        try
        {
            // Act
            var options = CopilotWorkflowExecutor.CreateClientOptions(workspace);

            // Assert
            var connection = options.Connection as ChildProcessRuntimeConnection
                ?? throw new AssertFailedException("Expected an owned stdio connection.");
            var environment = connection.Environment
                ?? throw new AssertFailedException("Expected an explicit child environment.");
            var executable = OperatingSystem.IsWindows() ? "copilot.exe" : "copilot";
            Assert.AreEqual(Path.Combine(
                AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", executable),
                connection.Path);
            Assert.IsFalse(environment.ContainsKey("COPILOT_CLI_PATH"));
            Assert.IsFalse(environment.ContainsKey("OTEL_INSTRUMENTATION_GENAI_CAPTURE_CONTENT"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", originalPath);
            Environment.SetEnvironmentVariable("OTEL_INSTRUMENTATION_GENAI_CAPTURE_CONTENT", originalTelemetry);
        }
    }

    [TestMethod]
    public async Task CreateClientOptions_ShouldUseSignedInUser_WhenCreatingClientForWorkspace()
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = new GitWorkspace(
            Path.Combine(root, "worktree"), "agentry/test", "base", Path.Combine(root, "evidence"));

        // Act
        var options = CopilotWorkflowExecutor.CreateClientOptions(workspace);

        // Assert
        await using var client = new CopilotClient(options);
        Assert.AreEqual(CopilotClientMode.CopilotCli, options.Mode);
        Assert.IsTrue(options.UseLoggedInUser);
        Assert.IsNull(options.BaseDirectory);
        Assert.AreEqual(workspace.Path, options.WorkingDirectory);
        Assert.IsFalse(Directory.Exists(root), "Constructing the client must not start a runtime or create state.");
    }

    [TestMethod]
    [DataRow("workspace_read_file", false, true)]
    [DataRow("unregistered_tool", false, false)]
    [DataRow("workspace_read_file", true, false)]
    public async Task CreateSessionConfig_ShouldEnforceToolApproval_WhenPermissionsAreRequested(
        string requestedTool, bool managedApprovalRequired, bool expectedApproval)
    {
        // Arrange
        var definition = SoftwareDevelopmentAgents.Define("fusion", "fusion", "fusion")[0];
        var function = AIFunctionFactory.Create(() => "Controlled data.", "workspace_read_file");
        var configuration = CopilotWorkflowExecutor.CreateSessionConfig(definition, [function], Path.GetTempPath());
        var request = new PermissionRequestCustomTool
        {
            ToolName = requestedTool,
            ToolDescription = "Read controlled workspace evidence.",
            ManagedApprovalRequired = managedApprovalRequired,
        };
        var handler = configuration.OnPermissionRequest
            ?? throw new AssertFailedException("No permission handler was configured.");

        // Act
        var decision = await handler(request, new PermissionInvocation { SessionId = "controlled-permission-test" });

        // Assert
#pragma warning disable GHCP001 // Exercise the same pinned experimental permission contract as the adapter.
        Assert.AreEqual(expectedApproval, decision is PermissionDecisionApproveOnce);
#pragma warning restore GHCP001
    }

    [TestMethod]
    public async Task CreateSessionConfig_ShouldRejectBuiltinShell_WhenACommandIsRequested()
    {
        // Arrange
        var definition = SoftwareDevelopmentAgents.Define("fusion", "fusion", "fusion")[0];
        var configuration = CopilotWorkflowExecutor.CreateSessionConfig(definition, [], Path.GetTempPath());
        var handler = configuration.OnPermissionRequest
            ?? throw new AssertFailedException("No permission handler was configured.");

        // Act
        var decision = await handler(new PermissionRequestShell
        {
            FullCommandText = "git checkout main",
            CanOfferSessionApproval = false,
            Commands = [],
            HasWriteFileRedirection = false,
            Intention = "Switch branch.",
            PossiblePaths = [],
            PossibleUrls = [],
        }, new PermissionInvocation { SessionId = "controlled-permission-test" });

        // Assert
#pragma warning disable GHCP001 // Exercise the same pinned experimental permission contract as the adapter.
        Assert.IsInstanceOfType<PermissionDecisionReject>(decision);
#pragma warning restore GHCP001
    }
}
