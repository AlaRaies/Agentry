namespace Agentry.Orchestration;

/// <summary>
/// Describes a step's reported result for workflow routing, not its execution state.
/// </summary>
public enum StepOutcome
{
    Completed = 1,
    NeedsRework = 2,
}
