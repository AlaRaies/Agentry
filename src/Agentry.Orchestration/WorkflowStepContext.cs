namespace Agentry.Orchestration;

/// <summary>
/// Contains explicit handoff data for one invocation, not a shared conversation.
/// PreviousResult is the immediate predecessor; ArtifactLinks also includes
/// historical references and does not imply that old test evidence is current.
/// </summary>
public sealed record WorkflowStepContext(
    string Task,
    string StepId,
    int Iteration,
    StepResult? PreviousResult,
    IReadOnlyList<string> ArtifactLinks);
