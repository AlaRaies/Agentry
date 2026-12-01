namespace Agentry.Orchestration.Execution;

// One route per outcome guarantees a single active owner of this state within a run.
internal sealed class WorkflowRunState
{
    internal WorkflowRunState(WorkflowInput input)
    {
        Input = input;
    }

    internal Guid AttemptId { get; } = Guid.NewGuid();

    internal WorkflowInput Input { get; }

    internal List<StepExecutionResult> Steps { get; } = [];

    internal WorkflowAttemptStatus? Status { get; set; }

    internal WorkflowStepContext CreateContext(string stepId)
    {
        var iteration = Steps.Count(step => step.StepId == stepId) + 1;
        var previousResult = Steps.Count == 0 ? Input.Feedback : Steps[^1].Result;
        var artifactLinks = Input.ArtifactLinks
            .Concat(Steps.SelectMany(step => step.Result.ArtifactLinks))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new WorkflowStepContext(Input.Task, stepId, iteration, previousResult, Array.AsReadOnly(artifactLinks));
    }
}
