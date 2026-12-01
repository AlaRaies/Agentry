namespace Agentry.Orchestration;

public sealed record StepExecutionResult
{
    public StepExecutionResult(string stepId, int iteration, StepResult result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepId);
        ArgumentOutOfRangeException.ThrowIfLessThan(iteration, 1);
        ArgumentNullException.ThrowIfNull(result);

        StepId = stepId;
        Iteration = iteration;
        Result = result;
    }

    public string StepId { get; }

    public int Iteration { get; }

    public StepResult Result { get; }
}
