using Agentry.Orchestration.Execution;

namespace Agentry.Orchestration;

public sealed class AIWorkflow
{
    internal AIWorkflow(
        string id,
        string startStepId,
        int maxIterations,
        WorkflowStep[] steps,
        WorkflowTransition[] transitions)
    {
        Id = id;
        StartStepId = startStepId;
        MaxIterations = maxIterations;
        Steps = Array.AsReadOnly(steps);
        Transitions = Array.AsReadOnly(transitions);
    }

    public string Id { get; }

    public string StartStepId { get; }

    public int MaxIterations { get; }

    public IReadOnlyList<WorkflowStep> Steps { get; }

    public IReadOnlyList<WorkflowTransition> Transitions { get; }

    /// <summary>
    /// Runs a fresh native MAF graph. The caller retains ownership of bindings.
    /// Dependency errors and cancellation propagate, rather than becoming business results.
    /// </summary>
    public Task<WorkflowAttempt> ExecuteAsync(WorkflowInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return NativeWorkflowRunner.ExecuteAsync(this, input, cancellationToken);
    }
}
