using Agentry.Orchestration;

namespace Agentry.Runtime.Execution;

public interface IWorkflowExecutor
{
    Task<WorkflowExecution> ExecuteAsync(Guid runId, string task, CancellationToken cancellationToken);
}

public sealed record WorkflowExecution(WorkflowAttempt Attempt, string Branch);
