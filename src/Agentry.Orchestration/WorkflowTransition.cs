namespace Agentry.Orchestration;

/// <summary>A null target explicitly ends the workflow with the reported outcome.</summary>
public sealed record WorkflowTransition(string FromStepId, StepOutcome Outcome, string? ToStepId);
