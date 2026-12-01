using Agentry.Orchestration.Agents;
using Agentry.Orchestration.Workflows;
using Microsoft.Extensions.AI;

namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class SoftwareDevelopmentAgentsTests
{
    [TestMethod]
    public async Task Create_ShouldApplyRoleModelsAndInstructions_WhenTheDefaultAgentsExecute()
    {
        // Arrange
        var observed = new List<(string? Model, string? Instructions)>();
        using var client = new ControlledChatClient((_, options, _) =>
        {
            observed.Add((options?.ModelId, options?.Instructions));
            return Task.FromResult(new ChatResponse(new ChatMessage(
                ChatRole.Assistant, """{"message":"Controlled result.","outcome":"Completed","artifactLinks":[]}""")));
        });
        var definitions = SoftwareDevelopmentAgents.Define("dev-model", "test-model", "review-model");
        using var developer = new WorkflowAgent(SoftwareDevelopmentAgents.Create(definitions[0], client));
        using var tester = new WorkflowAgent(SoftwareDevelopmentAgents.Create(definitions[1], client));
        using var validator = new WorkflowAgent(SoftwareDevelopmentAgents.Create(definitions[2], client));
        var workflow = SoftwareDevelopmentWorkflow.Create(developer, tester, validator);

        // Act
        var attempt = await workflow.ExecuteAsync(new WorkflowInput("Controlled acceptance task."));

        // Assert
        Assert.AreEqual(WorkflowAttemptStatus.Completed, attempt.Status);
        CollectionAssert.AreEqual(new[] { "dev-model", "test-model", "review-model" },
            observed.Select(item => item.Model).ToArray());
        StringAssert.Contains(observed[0].Instructions, "You are the developer");
        StringAssert.Contains(observed[1].Instructions, "independent tester");
        StringAssert.Contains(observed[2].Instructions, "You cannot edit files");
    }

    [TestMethod]
    public void Define_ShouldGiveEveryRoleTheRepositoryConventions_WhenConventionsAreSupplied()
    {
        // Arrange
        const string conventions = "Name tests <SUT>_Should<Expected>_When<Condition>.";

        // Act
        var definitions = SoftwareDevelopmentAgents.Define("dev-model", "test-model", "review-model", conventions);

        // Assert
        Assert.AreEqual(3, definitions.Count);
        Assert.IsTrue(definitions.All(definition => definition.Instructions.Contains(conventions, StringComparison.Ordinal)));
    }
}
