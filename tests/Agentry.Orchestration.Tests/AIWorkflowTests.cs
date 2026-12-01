using System.Collections.Concurrent;
using System.Text.Json;
using Agentry.Orchestration.Workflows;
using Microsoft.Extensions.AI;

namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class AIWorkflowTests
{
    [TestMethod]
    public async Task ExecuteAsync_ShouldBoundCyclesOutsideTheStartStep_WhenACustomWorkflowLoops()
    {
        // Arrange
        using var client = new ControlledChatClient(context => new StepResult(
            context.StepId,
            context.StepId == "review" ? StepOutcome.NeedsRework : StepOutcome.Completed));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var builder = new AIWorkflowBuilder("document-review", maxIterations: 2);
        var draft = builder.AgentStep("draft", agent);
        var review = builder.AgentStep("review", agent);
        var workflow = builder.StartWith(draft)
            .Connect(draft, StepOutcome.Completed, review)
            .EndWith(draft, StepOutcome.NeedsRework)
            .Connect(review, StepOutcome.NeedsRework, review)
            .EndWith(review)
            .Build();

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Review this document."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Exhausted, attempt.Status);
        CollectionAssert.AreEqual(
            new[] { "draft", "review", "review" },
            attempt.Steps.Select(step => step.StepId).ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldIsolateAttempts_WhenRunsOverlap()
    {
        // Arrange
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var contexts = new ConcurrentQueue<WorkflowStepContext>();
        using var client = new ControlledChatClient(async (messages, _, cancellationToken) =>
        {
            var context = ControlledChatClient.ReadContext(messages);
            contexts.Enqueue(context);

            if (context.Task == "First task." && context.StepId == "develop")
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }

            var reply = JsonSerializer.Serialize(new
            {
                message = context.Task,
                outcome = "Completed",
                artifactLinks = new[] { $"{context.Task}-{context.StepId}.txt" },
            });
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, reply));
        });
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);
        var firstRun = workflow.ExecuteAsync(new WorkflowInput("First task."), deadline.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        var secondRun = workflow.ExecuteAsync(new WorkflowInput("Second task."), deadline.Token);
        release.TrySetResult();
        var attempts = await Task.WhenAll(firstRun, secondRun).WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        Assert.AreNotEqual(attempts[0].AttemptId, attempts[1].AttemptId);
        Assert.IsTrue(attempts.All(attempt => attempt.Status == WorkflowAttemptStatus.Completed));

        foreach (var attempt in attempts)
        {
            Assert.AreEqual(3, attempt.Steps.Count);
            Assert.IsTrue(attempt.Steps.All(step => step.Result.Message == attempt.Input.Task));
        }

        foreach (var context in contexts.Where(context => context.PreviousResult is not null))
        {
            Assert.AreEqual(context.Task, context.PreviousResult?.Message);
            Assert.IsTrue(context.ArtifactLinks.All(link => link.StartsWith(context.Task, StringComparison.Ordinal)));
        }
    }
}
