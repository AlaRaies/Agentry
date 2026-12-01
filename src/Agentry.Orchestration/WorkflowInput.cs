namespace Agentry.Orchestration;

public sealed record WorkflowInput
{
    public WorkflowInput(
        string task,
        StepResult? feedback = null,
        IReadOnlyList<string>? artifactLinks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(task);

        Task = task;
        Feedback = feedback;
        ArtifactLinks = ArtifactReferences.Copy(artifactLinks);
    }

    public string Task { get; }

    public StepResult? Feedback { get; }

    public IReadOnlyList<string> ArtifactLinks { get; }
}
