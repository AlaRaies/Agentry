using Agentry.Orchestration;

namespace Agentry.Runtime.Execution;

public enum RunStatus
{
    Queued,
    Running,
    Completed,
    NeedsRework,
    Exhausted,
    Failed,
    Cancelled,
    TimedOut,
}

public sealed record RunSnapshot(
    Guid RunId,
    RunStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Branch,
    WorkflowAttempt? Attempt,
    string? FailureCode);
