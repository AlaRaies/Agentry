namespace Agentry.Orchestration.Spike;

public static class ControlledRoles
{
    public static CycleRoles Create(string scenario, bool blockTesting = false)
    {
        if (scenario is not ("accepted" or "test-rework" or "validation-rework" or "exhausted" or "validation-exhausted" or "dependency-failure"))
        {
            throw new ArgumentException("Unknown controlled scenario.", nameof(scenario));
        }

        return new CycleRoles(
            (request, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ValueTask.FromResult(new ArtifactReference(
                    $"controlled://{request.RunId}/attempt-{request.Attempt}"));
            },
            async (request, cancellationToken) =>
            {
                if (blockTesting)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (scenario == "dependency-failure")
                {
                    throw new IOException("Controlled dependency failure; this is not a failed test assertion.");
                }

                bool firstAttempt = request.Artifact.Location.EndsWith("/attempt-1", StringComparison.Ordinal);
                bool passed = scenario != "exhausted" && (scenario != "test-rework" || !firstAttempt);
                return new CheckResult(passed, passed ? "Controlled tests passed." : "Controlled test failure: revise the change.");
            },
            (request, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool firstAttempt = request.Artifact.Location.EndsWith("/attempt-1", StringComparison.Ordinal);
                bool passed = scenario != "validation-exhausted" && (scenario != "validation-rework" || !firstAttempt);
                return ValueTask.FromResult(new CheckResult(
                    passed, passed ? "Controlled validation accepted." : "Controlled review rejection: revise the change."));
            });
    }
}
