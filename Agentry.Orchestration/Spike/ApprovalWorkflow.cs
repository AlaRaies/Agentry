using Microsoft.Agents.AI.Workflows;

namespace Agentry.Orchestration.Spike;

public sealed record ApprovalRequest(string RunId, string Action);

public sealed record ApprovalResult(bool Approved);

public static class ApprovalWorkflow
{
    public static Workflow Build()
    {
        var prepare = new FunctionExecutor<CycleState, ApprovalRequest>(
            "prepare-approval",
            (state, _, _) => new ApprovalRequest(state.RunId, "Controlled approval; no external action."));
        RequestPort approval = RequestPort.Create<ApprovalRequest, bool>("approval");
        var finish = new FunctionExecutor<bool, ApprovalResult>(
            "finish-approval",
            (approved, _, _) => new ApprovalResult(approved));

        return new WorkflowBuilder(prepare)
            .AddEdge(prepare, approval)
            .AddEdge(approval, finish)
            .WithOutputFrom(finish)
            .Build();
    }
}
