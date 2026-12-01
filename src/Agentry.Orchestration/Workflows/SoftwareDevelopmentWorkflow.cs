namespace Agentry.Orchestration.Workflows;

public static class SoftwareDevelopmentWorkflow
{
    public static AIWorkflow Create(
        WorkflowAgent developer,
        WorkflowAgent tester,
        WorkflowAgent validator,
        int maxIterations = 3)
    {
        var workflow = new AIWorkflowBuilder("software-development", maxIterations);
        var develop = workflow.AgentStep("develop", developer);
        var test = workflow.AgentStep("test", tester);
        var validate = workflow.AgentStep("validate", validator);

        return workflow.StartWith(develop)
            .Connect(develop, StepOutcome.Completed, test)
            .Connect(develop, StepOutcome.NeedsRework, develop)
            .Connect(test, StepOutcome.Completed, validate)
            .Connect(test, StepOutcome.NeedsRework, develop)
            .Connect(validate, StepOutcome.NeedsRework, develop)
            .EndWith(validate)
            .Build();
    }
}
