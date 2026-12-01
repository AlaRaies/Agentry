namespace Agentry.Orchestration;

public sealed class WorkflowStep
{
    internal WorkflowStep(string id, WorkflowAgent agent)
    {
        Id = id;
        Agent = agent;
    }

    public string Id { get; }

    internal WorkflowAgent Agent { get; }
}
