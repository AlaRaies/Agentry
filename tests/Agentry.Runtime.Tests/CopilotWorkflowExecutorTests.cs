using Agentry.Orchestration.Agents;
using Agentry.Runtime.Execution;
using GitHub.Copilot;
using GitHub.Copilot.Rpc;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class CopilotWorkflowExecutorTests
{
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
