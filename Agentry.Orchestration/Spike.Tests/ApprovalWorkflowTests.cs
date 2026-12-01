using Microsoft.Agents.AI.Workflows;

namespace Agentry.Orchestration.Spike.Tests;

public sealed class ApprovalWorkflowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalWorkflow_ShouldWaitForResponse_WhenApprovalIsRequired(bool approved)
    {
        // Arrange
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            ApprovalWorkflow.Build(), new CycleState("approval-run", "Controlled approval."),
            cancellationToken: timeout.Token);
        var waitingEvents = new List<WorkflowEvent>();

        // Act
        await foreach (WorkflowEvent workflowEvent in run.WatchStreamAsync(
            blockOnPendingRequest: false, cancellationToken: timeout.Token))
        {
            waitingEvents.Add(workflowEvent);
        }
        ExternalRequest request = Assert.Single(waitingEvents.OfType<RequestInfoEvent>()).Request;
        await run.SendResponseAsync(request.CreateResponse(approved));
        var resumedEvents = new List<WorkflowEvent>();
        await foreach (WorkflowEvent workflowEvent in run.WatchStreamAsync(timeout.Token))
        {
            resumedEvents.Add(workflowEvent);
        }

        // Assert
        Assert.DoesNotContain(waitingEvents.OfType<ExecutorInvokedEvent>(), e => e.ExecutorId == "finish-approval");
        Assert.Empty(waitingEvents.OfType<WorkflowOutputEvent>());
        Assert.True(request.TryGetDataAs<ApprovalRequest>(out var payload));
        Assert.Equal("approval-run", payload.RunId);
        ApprovalResult result = Assert.Single(resumedEvents.OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<ApprovalResult>());
        Assert.Equal(approved, result.Approved);
    }
}
