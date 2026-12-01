namespace Agentry.Orchestration;

/// <summary>
/// Controls how much of the predecessor's result a step receives.
/// </summary>
public enum HandoffView
{
    /// <summary>The predecessor's message, outcome, comment and artifact references.</summary>
    Full = 1,

    /// <summary>
    /// Only artifact references. Use for independent checking steps so they judge
    /// the evidence rather than the predecessor's claims about it.
    /// </summary>
    ArtifactsOnly = 2,
}
