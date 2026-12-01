namespace Agentry.Orchestration;

/// <summary>
/// Serializable attempt data for host-managed private storage. It contains no agents,
/// credentials or resumable execution session. Retrying always starts a new run.
/// </summary>
public sealed record WorkflowAttempt
{
    public WorkflowAttempt(
        Guid attemptId,
        string workflowId,
        WorkflowInput input,
        WorkflowAttemptStatus status,
        IReadOnlyList<StepExecutionResult> steps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workflowId);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(steps);

        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        var savedSteps = steps.ToArray();

        if (savedSteps.Any(step => step is null))
        {
            throw new ArgumentException("Attempt steps must not contain null entries.", nameof(steps));
        }

        AttemptId = attemptId;
        WorkflowId = workflowId;
        Input = input;
        Status = status;
        Steps = Array.AsReadOnly(savedSteps);
    }

    public Guid AttemptId { get; }

    public string WorkflowId { get; }

    public WorkflowInput Input { get; }

    public WorkflowAttemptStatus Status { get; }

    public IReadOnlyList<StepExecutionResult> Steps { get; }

    public WorkflowInput CreateRetryInput()
    {
        var artifactLinks = Input.ArtifactLinks
            .Concat(Steps.SelectMany(step => step.Result.ArtifactLinks))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var feedback = Steps.Count == 0 ? Input.Feedback : Steps[^1].Result;

        return new WorkflowInput(Input.Task, feedback, artifactLinks);
    }
}
