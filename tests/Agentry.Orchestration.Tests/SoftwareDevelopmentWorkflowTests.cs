using System.Text.Json;
using Agentry.Orchestration.Workflows;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class SoftwareDevelopmentWorkflowTests
{
    [TestMethod]
    public async Task ExecuteAsync_ShouldHandOffResultsInOrder_WhenAllStepsComplete()
    {
        // Arrange
        var contexts = new List<WorkflowStepContext>();
        using var client = new ControlledChatClient(context =>
        {
            contexts.Add(context);
            return new StepResult(context.StepId, StepOutcome.Completed, [$"{context.StepId}.txt"]);
        });
        using var developer = new WorkflowAgent(new ChatClientAgent(client, instructions: "Develop the change."));
        using var tester = new WorkflowAgent(client, "Test the latest change independently.");
        using var validator = new WorkflowAgent(client, "Validate the change and its test evidence.");
        var workflow = SoftwareDevelopmentWorkflow.Create(developer, tester, validator);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Implement the requested change."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(
            new[] { "develop", "test", "validate" },
            attempt.Steps.Select(step => step.StepId).ToArray());
        Assert.IsNull(contexts[0].PreviousResult);
        Assert.AreEqual("develop", contexts[1].PreviousResult?.Message);
        Assert.AreEqual("test", contexts[2].PreviousResult?.Message);
        CollectionAssert.Contains(contexts[2].ArtifactLinks.ToArray(), "develop.txt");
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldReturnToDevelopmentWithFeedback_WhenTestingRequestsRework()
    {
        // Arrange
        var contexts = new List<WorkflowStepContext>();
        using var client = new ControlledChatClient(context =>
        {
            contexts.Add(context);
            var outcome = context.StepId == "test" && context.Iteration == 1
                ? StepOutcome.NeedsRework
                : StepOutcome.Completed;
            return new StepResult($"{context.StepId}-{context.Iteration}", outcome, comment: "Check the edge case.");
        });
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Implement the requested change."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(
            new[] { "develop", "test", "develop", "test", "validate" },
            attempt.Steps.Select(step => step.StepId).ToArray());
        Assert.AreEqual("test-1", contexts[2].PreviousResult?.Message);
        Assert.AreEqual("Check the edge case.", contexts[2].PreviousResult?.Comment);
        Assert.AreEqual("develop-2", contexts[3].PreviousResult?.Message);
        Assert.AreEqual("test-2", contexts[4].PreviousResult?.Message);
    }

    [TestMethod]
    [DataRow("develop")]
    [DataRow("validate")]
    public async Task ExecuteAsync_ShouldRerunDownstreamSteps_WhenAnAgentRequestsRework(string rejectingStep)
    {
        // Arrange
        using var client = new ControlledChatClient(context => new StepResult(
            context.StepId,
            context.StepId == rejectingStep && context.Iteration == 1
                ? StepOutcome.NeedsRework
                : StepOutcome.Completed));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);
        var expectedSteps = rejectingStep == "develop"
            ? new[] { "develop", "develop", "test", "validate" }
            : new[] { "develop", "test", "validate", "develop", "test", "validate" };

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Implement the requested change."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(expectedSteps, attempt.Steps.Select(step => step.StepId).ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldPreserveAnExhaustedAttempt_WhenThreeCyclesFail()
    {
        // Arrange
        using var client = new ControlledChatClient(context => new StepResult(
            $"{context.StepId}-{context.Iteration}",
            context.StepId == "test" ? StepOutcome.NeedsRework : StepOutcome.Completed,
            [$"{context.StepId}-{context.Iteration}.txt"],
            "The acceptance check still fails."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Preserve this task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Exhausted, attempt.Status);
        Assert.AreEqual(3, attempt.Steps.Count(step => step.StepId == "develop"));
        Assert.AreEqual(3, attempt.Steps.Count(step => step.StepId == "test"));
        Assert.IsFalse(attempt.Steps.Any(step => step.StepId == "validate"));
        var retryInput = attempt.CreateRetryInput();
        Assert.AreEqual("Preserve this task.", retryInput.Task);
        Assert.AreEqual("test-3", retryInput.Feedback?.Message);
        Assert.AreEqual("The acceptance check still fails.", retryInput.Feedback?.Comment);
        CollectionAssert.Contains(retryInput.ArtifactLinks.ToArray(), "develop-3.txt");
        CollectionAssert.Contains(retryInput.ArtifactLinks.ToArray(), "test-3.txt");
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldStartAFreshAttemptFromSavedData_WhenAnExhaustedAttemptIsRetried()
    {
        // Arrange
        var shouldReject = true;
        var contexts = new List<WorkflowStepContext>();
        using var client = new ControlledChatClient(context =>
        {
            contexts.Add(context);
            return new StepResult(
                "Attempt feedback.",
                shouldReject && context.StepId == "test" ? StepOutcome.NeedsRework : StepOutcome.Completed,
                [$"{context.StepId}-{context.Iteration}.txt"]);
        });
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);
        var original = await workflow.ExecuteAsync(new WorkflowInput("Preserve the task.", artifactLinks: ["input.md"]));
        var savedJson = JsonSerializer.Serialize(original);
        var restored = JsonSerializer.Deserialize<WorkflowAttempt>(savedJson)
            ?? throw new InvalidOperationException("The saved attempt was not restored.");
        shouldReject = false;
        contexts.Clear();

        // Act
        var retry = await workflow.ExecuteAsync(restored.CreateRetryInput());

        // Assert
        Assert.AreNotEqual(original.AttemptId, retry.AttemptId);
        Assert.AreEqual(WorkflowAttemptStatus.Completed, retry.Status);
        Assert.AreEqual(3, retry.Steps.Count);
        Assert.IsTrue(retry.Steps.All(step => step.Iteration == 1));
        Assert.AreEqual("Preserve the task.", contexts[0].Task);
        Assert.AreEqual(StepOutcome.NeedsRework, contexts[0].PreviousResult?.Outcome);
        CollectionAssert.Contains(contexts[0].ArtifactLinks.ToArray(), "input.md");
        CollectionAssert.Contains(contexts[0].ArtifactLinks.ToArray(), "develop-3.txt");
        CollectionAssert.Contains(contexts[0].ArtifactLinks.ToArray(), "test-3.txt");
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldPropagateDependencyFailure_WhenAnAgentThrows()
    {
        // Arrange
        var failure = new HttpRequestException("Controlled dependency failure.");
        using var client = new ControlledChatClient((_, _, _) => Task.FromException<ChatResponse>(failure));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => workflow.ExecuteAsync(new WorkflowInput("Run the task.")));

        // Assert
        Assert.AreSame(failure, exception.InnerException);
        StringAssert.Contains(exception.Message, "'develop'");
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldReadTheFinalMessage_WhenAnAgentNarratesBeforeAnswering()
    {
        // Arrange
        using var client = new ControlledChatClient((_, _, _) => Task.FromResult(new ChatResponse(
        [
            new ChatMessage(ChatRole.Assistant, "I'll check the workspace first."),
            new ChatMessage(ChatRole.Assistant, """{"message":"Done.","outcome":"Completed","artifactLinks":[]}"""),
        ])));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Run the task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldRejectInvalidAgentOutput_WhenNoStructuredResultIsReturned()
    {
        // Arrange
        using var client = new ControlledChatClient((_, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "I did it."))));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => workflow.ExecuteAsync(new WorkflowInput("Run the task.")));

        // Assert
        var parseFailure = exception.InnerException
            ?? throw new AssertFailedException("Expected the step's parse failure to be preserved.");
        StringAssert.Contains(parseFailure.Message, "not a JSON step result");
        Assert.IsInstanceOfType<JsonException>(parseFailure.InnerException);
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldCancelWithoutStartingLaterSteps_WhenTheCallerCancels()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource<ChatResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var client = new ControlledChatClient(async (_, _, cancellationToken) =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            return await blocked.Task.WaitAsync(cancellationToken);
        });
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);
        var execution = workflow.ExecuteAsync(new WorkflowInput("Run the task."), cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => execution.WaitAsync(TimeSpan.FromSeconds(10)));

        // Assert
        Assert.AreEqual(1, calls);
    }
}
