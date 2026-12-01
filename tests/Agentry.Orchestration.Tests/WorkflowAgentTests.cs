using System.Text.Json;
using Agentry.Orchestration.Workflows;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class WorkflowAgentTests
{
    [TestMethod]
    public async Task ExecuteAsync_ShouldUseTheExplicitResultMapper_WhenAnExistingAgentReturnsPlainText()
    {
        // Arrange
        using var client = new ControlledChatClient((_, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Caller-defined result."))));
        using var agent = new WorkflowAgent(
            new ChatClientAgent(client),
            response => new StepResult(response.Text, StepOutcome.Completed));
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Run the task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        Assert.IsTrue(attempt.Steps.All(step => step.Result.Message == "Caller-defined result."));
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldPreserveTypedExtensions_WhenPassingResultsToTheNextAgent()
    {
        // Arrange
        var receivedIssueCounts = new List<int>();
        using var client = new ControlledChatClient((messages, _, _) =>
        {
            var message = messages.Last(message => message.Role == ChatRole.User).Text;
            using var document = JsonDocument.Parse(message[message.IndexOf('{')..]);
            var previousResult = document.RootElement.GetProperty("previousResult");

            if (previousResult.ValueKind != JsonValueKind.Null)
            {
                receivedIssueCounts.Add(previousResult.GetProperty("issueCount").GetInt32());
            }

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Reviewed.")));
        });
        using var agent = new WorkflowAgent(new ChatClientAgent(client), _ => new ReviewResult(2));
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Run the task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(new[] { 2, 2 }, receivedIssueCounts);
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldExposeToolsWithoutForcingTheirInvocation_WhenTheHostSuppliesCapabilities()
    {
        // Arrange
        var exposedTools = new List<string>();
        var toolCalls = 0;
        var tool = AIFunctionFactory.Create(() =>
        {
            toolCalls++;
            return "Passed.";
        }, "run_tests");
        using var client = new ControlledChatClient((_, options, _) =>
        {
            exposedTools.AddRange(options?.Tools?.Select(candidate => candidate.Name) ?? []);
            var response = new ChatMessage(
                ChatRole.Assistant,
                """{"message":"Reported result.","outcome":"Completed","artifactLinks":[]}""");
            return Task.FromResult(new ChatResponse(response));
        });
        using var agent = new WorkflowAgent(client, "Choose tools appropriate to your task.", tools: [tool]);
        var workflow = SoftwareDevelopmentWorkflow.Create(agent, agent, agent);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Run the task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(new[] { "run_tests", "run_tests", "run_tests" }, exposedTools);
        Assert.AreEqual(0, toolCalls);
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldHidePredecessorClaims_WhenTheStepUsesAnArtifactsOnlyHandoff()
    {
        // Arrange
        string? testerPrompt = null;
        using var developerClient = new ControlledChatClient((_, _, _) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                """{"message":"All tests pass.","outcome":"Completed","artifactLinks":["build-report.txt"]}"""))));
        using var testerClient = new ControlledChatClient((messages, _, _) =>
        {
            testerPrompt = messages.Last(message => message.Role == ChatRole.User).Text;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                """{"message":"Checked.","outcome":"Completed","artifactLinks":[]}""")));
        });
        using var developer = new WorkflowAgent(new ChatClientAgent(developerClient));
        using var tester = new WorkflowAgent(new ChatClientAgent(testerClient), handoff: HandoffView.ArtifactsOnly);
        var workflow = SoftwareDevelopmentWorkflow.Create(developer, tester, tester);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Run the task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        Assert.IsNotNull(testerPrompt);
        Assert.IsFalse(testerPrompt.Contains("All tests pass.", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(testerPrompt[testerPrompt.IndexOf('{')..]);
        Assert.AreEqual(JsonValueKind.Null, document.RootElement.GetProperty("previousResult").ValueKind);
        Assert.AreEqual("build-report.txt", document.RootElement.GetProperty("artifactLinks")[0].GetString());
    }

    [TestMethod]
    public void Dispose_ShouldLeaveTheClientUsable_WhenTheBindingBorrowsIt()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => new StepResult("Result.", StepOutcome.Completed));
        var binding = new WorkflowAgent(client, "Perform the assigned step.");

        // Act
        binding.Dispose();

        // Assert
        Assert.IsFalse(client.IsDisposed);
    }

    private sealed record ReviewResult : StepResult
    {
        public ReviewResult(int issueCount)
            : base("Reviewed.", StepOutcome.Completed)
        {
            IssueCount = issueCount;
        }

        public int IssueCount { get; }
    }
}
