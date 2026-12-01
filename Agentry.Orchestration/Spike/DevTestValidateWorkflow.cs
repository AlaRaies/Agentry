using System.Diagnostics;
using Microsoft.Agents.AI.Workflows;

namespace Agentry.Orchestration.Spike;

public static class DevTestValidateWorkflow
{
    public static Workflow Build(CycleRoles roles, int maxAttempts = 3, ActivitySource? telemetrySource = null)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(roles.Develop);
        ArgumentNullException.ThrowIfNull(roles.Test);
        ArgumentNullException.ThrowIfNull(roles.Validate);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

        var develop = new FunctionExecutor<CycleState, CycleState>(
            "develop",
            (state, _, cancellationToken) => DevelopAsync(roles, state, maxAttempts, cancellationToken));
        var test = new FunctionExecutor<CycleState, CycleState>(
            "test",
            (state, _, cancellationToken) => TestAsync(roles, state, cancellationToken));
        var validate = new FunctionExecutor<CycleState, CycleState>(
            "validate",
            (state, _, cancellationToken) => ValidateAsync(roles, state, cancellationToken));
        var finish = new FunctionExecutor<CycleState, CycleResult>(
            "finish",
            (state, _, _) => Finish(state));

        return new WorkflowBuilder(develop)
            .AddEdge(develop, test)
            .AddEdge<CycleState>(test, validate, state => state is { Tests.Passed: true })
            .AddEdge<CycleState>(test, develop, state => state is { Tests.Passed: false } && state.Attempt < maxAttempts)
            .AddEdge<CycleState>(test, finish, state => state is { Tests.Passed: false } && state.Attempt >= maxAttempts)
            .AddEdge<CycleState>(validate, develop, state => state is { Validation.Passed: false } && state.Attempt < maxAttempts)
            .AddEdge<CycleState>(validate, finish, state =>
                state is { Validation: not null } && (state.Validation.Passed || state.Attempt >= maxAttempts))
            .WithOutputFrom(finish)
            .WithOpenTelemetry(activitySource: telemetrySource)
            .Build();
    }

    private static async ValueTask<CycleState> DevelopAsync(
        CycleRoles roles,
        CycleState state,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(state.RunId);
        ArgumentException.ThrowIfNullOrWhiteSpace(state.Goal);
        ArgumentOutOfRangeException.ThrowIfNegative(state.Attempt);
        if (state.Attempt >= maxAttempts)
        {
            throw new InvalidOperationException("The development attempt budget is exhausted.");
        }

        var request = new DevelopmentRequest(
            state.RunId, state.Goal, state.Attempt + 1, state.Artifact, state.Feedback);
        ArtifactReference artifact = await roles.Develop(request, cancellationToken);
        ArgumentNullException.ThrowIfNull(artifact);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifact.Location);

        return state with
        {
            Attempt = request.Attempt,
            Artifact = artifact,
            Tests = null,
            Validation = null,
            Feedback = null
        };
    }

    private static async ValueTask<CycleState> TestAsync(
        CycleRoles roles,
        CycleState state,
        CancellationToken cancellationToken)
    {
        ArtifactReference artifact = state.Artifact
            ?? throw new InvalidOperationException("Testing requires a development artifact.");
        CheckResult tests = await roles.Test(new TestRequest(state.RunId, state.Goal, artifact), cancellationToken);
        ValidateCheckResult(tests);

        return state with { Tests = tests, Feedback = tests.Passed ? null : tests.Details };
    }

    private static async ValueTask<CycleState> ValidateAsync(
        CycleRoles roles,
        CycleState state,
        CancellationToken cancellationToken)
    {
        ArtifactReference artifact = state.Artifact
            ?? throw new InvalidOperationException("Validation requires a development artifact.");
        CheckResult tests = state.Tests
            ?? throw new InvalidOperationException("Validation requires test evidence.");
        if (!tests.Passed)
        {
            throw new InvalidOperationException("Validation requires passing test evidence.");
        }

        CheckResult validation = await roles.Validate(
            new ValidationRequest(state.RunId, state.Goal, artifact, tests), cancellationToken);
        ValidateCheckResult(validation);

        return state with { Validation = validation, Feedback = validation.Passed ? null : validation.Details };
    }

    private static CycleResult Finish(CycleState state)
    {
        ArtifactReference artifact = state.Artifact
            ?? throw new InvalidOperationException("A terminal result requires an artifact.");
        CheckResult tests = state.Tests
            ?? throw new InvalidOperationException("A terminal result requires test evidence.");
        CycleStatus status = state.Validation?.Passed == true ? CycleStatus.Accepted : CycleStatus.NeedsAttention;
        return new CycleResult(state.RunId, status, state.Attempt, artifact, tests, state.Validation);
    }

    private static void ValidateCheckResult(CheckResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(result.Details);
    }
}
