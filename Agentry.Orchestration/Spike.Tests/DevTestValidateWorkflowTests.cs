using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Agents.AI.Workflows;

namespace Agentry.Orchestration.Spike.Tests;

public sealed class DevTestValidateWorkflowTests
{
    [Theory]
    [InlineData("accepted", CycleStatus.Accepted, 1)]
    [InlineData("test-rework", CycleStatus.Accepted, 2)]
    [InlineData("validation-rework", CycleStatus.Accepted, 2)]
    [InlineData("exhausted", CycleStatus.NeedsAttention, 3)]
    [InlineData("validation-exhausted", CycleStatus.NeedsAttention, 3)]
    public async Task DevTestValidateWorkflow_ShouldReturnExpectedOutcome_WhenFollowingControlledPaths(
        string scenario, CycleStatus expectedStatus, int expectedAttempts)
    {
        // Arrange
        Workflow workflow = DevTestValidateWorkflow.Build(ControlledRoles.Create(scenario));
        var input = new CycleState("run-a", "Exercise the development cycle.");

        // Act
        IReadOnlyList<WorkflowEvent> events = await ExecuteAsync(workflow, input);

        // Assert
        CycleResult result = Assert.Single(events.OfType<WorkflowOutputEvent>()
            .Select(workflowEvent => workflowEvent.Data).OfType<CycleResult>());
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(expectedAttempts, result.Attempts);
        Assert.Equal($"controlled://run-a/attempt-{expectedAttempts}", result.Artifact.Location);
        Assert.Equal(expectedAttempts, events.OfType<ExecutorInvokedEvent>().Count(e => e.ExecutorId == "develop"));
        Assert.Empty(events.OfType<WorkflowErrorEvent>());
        if (scenario == "exhausted")
        {
            Assert.DoesNotContain(events.OfType<ExecutorInvokedEvent>(), e => e.ExecutorId == "validate");
        }
    }

    [Theory]
    [InlineData("exhausted")]
    [InlineData("validation-exhausted")]
    public async Task DevTestValidateWorkflow_ShouldReturnNeedsAttention_WhenFirstAttemptExhaustsBudget(string scenario)
    {
        // Arrange
        Workflow workflow = DevTestValidateWorkflow.Build(ControlledRoles.Create(scenario), maxAttempts: 1);

        // Act
        IReadOnlyList<WorkflowEvent> events = await ExecuteAsync(workflow, new CycleState("single", "One attempt only."));

        // Assert
        CycleResult result = Assert.Single(events.OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<CycleResult>());
        Assert.Equal(CycleStatus.NeedsAttention, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Single(events.OfType<ExecutorInvokedEvent>(), e => e.ExecutorId == "develop");
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldPassArtifactEvidenceAndFeedback_WhenValidationRequestsRework()
    {
        // Arrange
        var developmentRequests = new List<DevelopmentRequest>();
        var testRequests = new List<TestRequest>();
        var validationRequests = new List<ValidationRequest>();
        var roles = new CycleRoles(
            (request, _) =>
            {
                developmentRequests.Add(request);
                return ValueTask.FromResult(new ArtifactReference($"change-{request.Attempt}"));
            },
            (request, _) =>
            {
                testRequests.Add(request);
                return ValueTask.FromResult(new CheckResult(true, $"Evidence for {request.Artifact.Location}"));
            },
            (request, _) =>
            {
                validationRequests.Add(request);
                bool accepted = request.Artifact.Location == "change-2";
                return ValueTask.FromResult(new CheckResult(accepted, accepted ? "Accepted." : "Handle the missing edge case."));
            });

        // Act
        IReadOnlyList<WorkflowEvent> events = await ExecuteAsync(
            DevTestValidateWorkflow.Build(roles), new CycleState("run-b", "Handle edge cases."));

        // Assert
        Assert.Collection(developmentRequests,
            first => Assert.Null(first.PreviousArtifact),
            second =>
            {
                Assert.Equal(new ArtifactReference("change-1"), second.PreviousArtifact);
                Assert.Equal("Handle the missing edge case.", second.Feedback);
            });
        Assert.Equal(new ArtifactReference("change-2"), testRequests[1].Artifact);
        Assert.Equal(new CheckResult(true, "Evidence for change-2"), validationRequests[1].Tests);
        Assert.Equal("run-b", validationRequests[1].RunId);
        Assert.Equal("Handle edge cases.", validationRequests[1].Goal);
        Assert.Single(events.OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<CycleResult>());
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldStopWithoutAccepting_WhenDependencyFails()
    {
        // Arrange
        Workflow workflow = DevTestValidateWorkflow.Build(ControlledRoles.Create("dependency-failure"));

        // Act
        IReadOnlyList<WorkflowEvent> events = await ExecuteAsync(workflow, new CycleState("failure", "Exercise failure."));

        // Assert
        Assert.Contains(events, e => e is ExecutorFailedEvent or WorkflowErrorEvent);
        Assert.Empty(events.OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<CycleResult>());
        Assert.DoesNotContain(events.OfType<ExecutorInvokedEvent>(), e => e.ExecutorId == "validate");
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldReturnTestFeedbackToDeveloper_WhenTestsFail()
    {
        // Arrange
        var developmentRequests = new List<DevelopmentRequest>();
        CycleRoles controlled = ControlledRoles.Create("test-rework");
        CycleRoles roles = controlled with
        {
            Develop = (request, cancellationToken) =>
            {
                developmentRequests.Add(request);
                return controlled.Develop(request, cancellationToken);
            }
        };

        // Act
        await ExecuteAsync(DevTestValidateWorkflow.Build(roles), new CycleState("feedback", "Fix a failing test."));

        // Assert
        Assert.Equal(2, developmentRequests.Count);
        Assert.Equal("Controlled test failure: revise the change.", developmentRequests[1].Feedback);
        Assert.Equal(new ArtifactReference("controlled://feedback/attempt-1"), developmentRequests[1].PreviousArtifact);
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldKeepRunsIndependent_WhenExecutionsOverlap()
    {
        // Arrange
        var bothDeveloping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int developing = 0;
        CycleRoles controlled = ControlledRoles.Create("accepted");
        CycleRoles roles = controlled with
        {
            Develop = async (request, cancellationToken) =>
            {
                if (Interlocked.Increment(ref developing) == 2)
                {
                    bothDeveloping.SetResult();
                }

                await bothDeveloping.Task.WaitAsync(cancellationToken);
                return await controlled.Develop(request, cancellationToken);
            }
        };

        // Act
        IReadOnlyList<WorkflowEvent>[] executions = await Task.WhenAll(
            ExecuteAsync(DevTestValidateWorkflow.Build(roles), new CycleState("first", "First goal.")),
            ExecuteAsync(DevTestValidateWorkflow.Build(roles), new CycleState("second", "Second goal.")));

        // Assert
        CycleResult first = Assert.Single(executions[0].OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<CycleResult>());
        CycleResult second = Assert.Single(executions[1].OfType<WorkflowOutputEvent>().Select(e => e.Data).OfType<CycleResult>());
        Assert.Equal("controlled://first/attempt-1", first.Artifact.Location);
        Assert.Equal("controlled://second/attempt-1", second.Artifact.Location);
        Assert.Equal(2, developing);
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldCancelActiveRole_WhenExecutionIsCancelled()
    {
        // Arrange
        var testStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var testCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CycleRoles roles = ControlledRoles.Create("accepted") with
        {
            Test = async (_, cancellationToken) =>
            {
                testStarted.SetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    return new CheckResult(true, "Unreachable.");
                }
                finally
                {
                    testCancelled.TrySetResult();
                }
            }
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            DevTestValidateWorkflow.Build(roles), new CycleState("cancel", "Cancel active work."),
            cancellationToken: timeout.Token);

        // Act
        await testStarted.Task.WaitAsync(timeout.Token);
        await run.CancelRunAsync();
        await testCancelled.Task.WaitAsync(timeout.Token);
        var outputs = new List<CycleResult>();
        await foreach (WorkflowEvent workflowEvent in run.WatchStreamAsync(timeout.Token))
        {
            if (workflowEvent is WorkflowOutputEvent { Data: CycleResult result })
            {
                outputs.Add(result);
            }
        }

        // Assert
        Assert.True(testCancelled.Task.IsCompletedSuccessfully);
        Assert.Empty(outputs);
    }

    [Fact]
    public async Task DevTestValidateWorkflow_ShouldTraceExecutionWithoutGoalContent_WhenTelemetryIsEnabled()
    {
        // Arrange
        using var source = new ActivitySource("Agentry.Orchestration.Spike.Tests");
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = candidate => ReferenceEquals(candidate, source),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        Workflow workflow = DevTestValidateWorkflow.Build(ControlledRoles.Create("accepted"), telemetrySource: source);
        const string privateGoal = "Private goal content must not appear in workflow telemetry.";

        // Act
        await ExecuteAsync(workflow, new CycleState("telemetry", privateGoal));

        // Assert
        Assert.Contains(activities, activity => Equals(activity.GetTagItem("executor.id"), "develop"));
        Assert.Contains(activities, activity => Equals(activity.GetTagItem("executor.id"), "test"));
        Assert.Contains(activities, activity => Equals(activity.GetTagItem("executor.id"), "validate"));
        Assert.DoesNotContain(activities.SelectMany(activity => activity.TagObjects),
            tag => tag.Value?.ToString()?.Contains(privateGoal, StringComparison.Ordinal) == true);
    }

    private static async Task<IReadOnlyList<WorkflowEvent>> ExecuteAsync(Workflow workflow, CycleState input)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            workflow, input, cancellationToken: timeout.Token);
        var events = new List<WorkflowEvent>();
        await foreach (WorkflowEvent workflowEvent in run.WatchStreamAsync(timeout.Token))
        {
            events.Add(workflowEvent);
        }

        return events;
    }
}
