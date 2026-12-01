using Agentry.Orchestration;
using Agentry.Runtime.Configuration;
using Agentry.Runtime.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class RunCoordinatorTests
{
    [TestMethod]
    public async Task ExecuteAsync_ShouldStoreTheAttempt_WhenTheExecutorCompletes()
    {
        // Arrange
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new ControlledExecutor((id, task, _) =>
        {
            entered.TrySetResult();
            var attempt = new WorkflowAttempt(id, "software-development", new WorkflowInput(task),
                WorkflowAttemptStatus.Completed,
                [new StepExecutionResult("validate", 1, new StepResult("Controlled result.", StepOutcome.Completed))]);
            return Task.FromResult(new WorkflowExecution(attempt, $"agentry/{id:N}"));
        });
        using var coordinator = new RunCoordinator(executor, Options.Create(new RuntimeOptions()),
            NullLogger<RunCoordinator>.Instance);
        Assert.IsTrue(coordinator.TryStart("Controlled task.", out var queued));

        // Act
        await coordinator.StartAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await coordinator.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        var result = coordinator.Get(queued?.RunId ?? throw new AssertFailedException("No run was queued."));
        Assert.IsNotNull(result);
        Assert.AreEqual(RunStatus.Completed, result.Status);
        Assert.AreEqual("Controlled task.", result.Attempt?.Input.Task);
        Assert.IsNotNull(result.FinishedAt);
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldKeepPrivateFailureDetailsOutOfSnapshots_WhenTheExecutorFails()
    {
        // Arrange
        const string privateCause = "controlled-private-dependency-detail";
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new ControlledExecutor((_, _, _) =>
        {
            entered.TrySetResult();
            throw new InvalidOperationException(privateCause);
        });
        using var coordinator = new RunCoordinator(executor, Options.Create(new RuntimeOptions()),
            NullLogger<RunCoordinator>.Instance);
        Assert.IsTrue(coordinator.TryStart("Controlled task.", out var queued));

        // Act
        await coordinator.StartAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await coordinator.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        var result = coordinator.Get(queued?.RunId ?? throw new AssertFailedException("No run was queued."));

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(RunStatus.Failed, result.Status);
        Assert.AreEqual("workflow-failed", result.FailureCode);
        Assert.IsFalse(System.Text.Json.JsonSerializer.Serialize(result).Contains(privateCause, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ExecuteAsync_ShouldLogTheOriginalException_WhenTheExecutorFails()
    {
        // Arrange
        var failure = new InvalidOperationException("Controlled executor failure.");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new ControlledExecutor((_, _, _) =>
        {
            entered.TrySetResult();
            throw failure;
        });
        var logger = new RecordingLogger<RunCoordinator>();
        using var coordinator = new RunCoordinator(executor, Options.Create(new RuntimeOptions()), logger);
        Assert.IsTrue(coordinator.TryStart("Controlled task.", out _));

        // Act
        await coordinator.StartAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await coordinator.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        var error = logger.Entries.Single(entry => entry.Level == LogLevel.Error);
        Assert.AreSame(failure, error.Exception);
    }

    [TestMethod]
    public async Task StopAsync_ShouldCancelQueuedRunsWithoutStartingThem_WhenTheHostStops()
    {
        // Arrange
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource<WorkflowExecution>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var executor = new ControlledExecutor((_, _, cancellationToken) =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            return blocked.Task.WaitAsync(cancellationToken);
        });
        using var coordinator = new RunCoordinator(executor, Options.Create(new RuntimeOptions()),
            NullLogger<RunCoordinator>.Instance);
        Assert.IsTrue(coordinator.TryStart("Current task.", out var current));
        await coordinator.StartAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(coordinator.TryStart("Queued task.", out var queued));

        // Act
        await coordinator.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        Assert.AreEqual(1, calls);
        Assert.AreEqual(RunStatus.Cancelled, coordinator.Get(
            current?.RunId ?? throw new AssertFailedException("No current run."))?.Status);
        var waiting = coordinator.Get(queued?.RunId ?? throw new AssertFailedException("No queued run."));
        Assert.IsNotNull(waiting);
        Assert.AreEqual(RunStatus.Cancelled, waiting.Status);
        Assert.IsNull(waiting.StartedAt);
    }

    [TestMethod]
    public void TryStart_ShouldRejectOverflow_WhenTheBoundedQueueIsFull()
    {
        // Arrange
        var executor = new ControlledExecutor((_, _, _) => throw new AssertFailedException("No execution expected."));
        using var coordinator = new RunCoordinator(executor,
            Options.Create(new RuntimeOptions { QueueCapacity = 1 }), NullLogger<RunCoordinator>.Instance);
        Assert.IsTrue(coordinator.TryStart("First task.", out _));

        // Act
        var accepted = coordinator.TryStart("Second task.", out var rejected);

        // Assert
        Assert.IsFalse(accepted);
        Assert.IsNull(rejected);
    }
}

internal sealed class ControlledExecutor(
    Func<Guid, string, CancellationToken, Task<WorkflowExecution>> execute) : IWorkflowExecutor
{
    public Task<WorkflowExecution> ExecuteAsync(Guid runId, string task, CancellationToken cancellationToken)
    {
        return execute(runId, task, cancellationToken);
    }
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, Exception? Exception)> _entries = new();

    public IReadOnlyCollection<(LogLevel Level, Exception? Exception)> Entries => _entries.ToArray();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _entries.Enqueue((logLevel, exception));
    }
}
