namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class AIWorkflowBuilderTests
{
    [TestMethod]
    public void Build_ShouldRejectMissingOutcomeRoutes_WhenAStepCouldEndImplicitly()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => throw new AssertFailedException("No agent should run."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var builder = new AIWorkflowBuilder("incomplete");
        var step = builder.AgentStep("review", agent);
        builder.StartWith(step).EndWith(step);

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        // Assert
        StringAssert.Contains(exception.Message, "NeedsRework");
    }

    [TestMethod]
    public void Connect_ShouldRejectForeignSteps_WhenHandlesComeFromDifferentBuilders()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => throw new AssertFailedException("No agent should run."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var first = new AIWorkflowBuilder("first");
        var second = new AIWorkflowBuilder("second");
        var from = first.AgentStep("review", agent);
        var foreign = second.AgentStep("review", agent);

        // Act
        var exception = Assert.ThrowsExactly<ArgumentException>(() => first.Connect(from, StepOutcome.Completed, foreign));

        // Assert
        Assert.AreEqual("step", exception.ParamName);
    }

    [TestMethod]
    public void Connect_ShouldRejectAmbiguousRoutes_WhenAnOutcomeAlreadyHasADestination()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => throw new AssertFailedException("No agent should run."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var builder = new AIWorkflowBuilder("ambiguous");
        var step = builder.AgentStep("review", agent);
        builder.EndWith(step);

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(
            () => builder.Connect(step, StepOutcome.Completed, step));

        // Assert
        StringAssert.Contains(exception.Message, "already has a route");
    }

    [TestMethod]
    public void AgentStep_ShouldRejectDuplicateIdentities_WhenANameIsAlreadyRegistered()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => throw new AssertFailedException("No agent should run."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var builder = new AIWorkflowBuilder("duplicate");
        builder.AgentStep("review", agent);

        // Act
        var exception = Assert.ThrowsExactly<ArgumentException>(() => builder.AgentStep("review", agent));

        // Assert
        Assert.AreEqual("id", exception.ParamName);
    }

    [TestMethod]
    public void Build_ShouldRejectUnreachableSteps_WhenANodeIsDisconnected()
    {
        // Arrange
        using var client = new ControlledChatClient(_ => throw new AssertFailedException("No agent should run."));
        using var agent = new WorkflowAgent(client, "Perform the assigned step.");
        var builder = new AIWorkflowBuilder("disconnected");
        var start = builder.AgentStep("start", agent);
        var disconnected = builder.AgentStep("disconnected", agent);
        builder.StartWith(start)
            .EndWith(start)
            .EndWith(start, StepOutcome.NeedsRework)
            .EndWith(disconnected)
            .EndWith(disconnected, StepOutcome.NeedsRework);

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        // Assert
        StringAssert.Contains(exception.Message, "reachable");
    }
}
