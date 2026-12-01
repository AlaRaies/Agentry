namespace Agentry.Orchestration;

/// <summary>
/// Provides an immutable handoff between steps. Workflow-specific records can
/// derive from this record to carry additional typed data.
/// </summary>
public record StepResult
{
    /// <summary>
    /// Creates a result without resolving artifact references or accessing their contents.
    /// The caller retains ownership of the supplied collection; its contents are copied.
    /// </summary>
    public StepResult(
        string message,
        StepOutcome outcome,
        IReadOnlyList<string>? artifactLinks = null,
        string? comment = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A defined step outcome is required.");
        }

        Message = message;
        Outcome = outcome;
        ArtifactLinks = ArtifactReferences.Copy(artifactLinks);
        Comment = comment;
    }

    public string Message { get; }

    public IReadOnlyList<string> ArtifactLinks { get; }

    public StepOutcome Outcome { get; }

    public string? Comment { get; }
}
