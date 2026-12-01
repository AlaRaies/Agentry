namespace Agentry.Orchestration.Spike;

public sealed record ArtifactReference(string Location);

public sealed record CheckResult(bool Passed, string Details);

public sealed record CycleState(
    string RunId,
    string Goal,
    int Attempt = 0,
    ArtifactReference? Artifact = null,
    CheckResult? Tests = null,
    CheckResult? Validation = null,
    string? Feedback = null);

public sealed record DevelopmentRequest(
    string RunId,
    string Goal,
    int Attempt,
    ArtifactReference? PreviousArtifact,
    string? Feedback);

public sealed record TestRequest(string RunId, string Goal, ArtifactReference Artifact);

public sealed record ValidationRequest(
    string RunId,
    string Goal,
    ArtifactReference Artifact,
    CheckResult Tests);

public enum CycleStatus
{
    Accepted,
    NeedsAttention
}

public sealed record CycleResult(
    string RunId,
    CycleStatus Status,
    int Attempts,
    ArtifactReference Artifact,
    CheckResult Tests,
    CheckResult? Validation);

public sealed record CycleRoles(
    Func<DevelopmentRequest, CancellationToken, ValueTask<ArtifactReference>> Develop,
    Func<TestRequest, CancellationToken, ValueTask<CheckResult>> Test,
    Func<ValidationRequest, CancellationToken, ValueTask<CheckResult>> Validate);
