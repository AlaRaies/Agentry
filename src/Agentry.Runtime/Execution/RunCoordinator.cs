using System.Diagnostics;
using System.Threading.Channels;
using Agentry.Orchestration;
using Agentry.Runtime.Configuration;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Execution;

public sealed class RunCoordinator : BackgroundService
{
    public const string ActivitySourceName = "Agentry.Runtime";
    private static readonly ActivitySource Activities = new(ActivitySourceName);
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Entry> _runs = [];
    private readonly Channel<Entry> _queue;
    private readonly IWorkflowExecutor _executor;
    private readonly RuntimeOptions _options;
    private readonly ILogger<RunCoordinator> _logger;

    public RunCoordinator(IWorkflowExecutor executor, IOptions<RuntimeOptions> options, ILogger<RunCoordinator> logger)
    {
        _executor = executor;
        _options = options.Value;
        _logger = logger;
        _queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(_options.QueueCapacity)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public bool TryStart(string task, out RunSnapshot? snapshot)
    {
        lock (_sync)
        {
            Entry? oldest = null;

            if (_runs.Count >= _options.RetainedRuns)
            {
                oldest = _runs.Values.Where(entry => entry.FinishedAt is not null).MinBy(entry => entry.CreatedAt);

                if (oldest is null)
                {
                    snapshot = null;
                    return false;
                }
            }

            var entry = new Entry(Guid.NewGuid(), task);

            if (!_queue.Writer.TryWrite(entry))
            {
                snapshot = null;
                return false;
            }

            if (oldest is not null)
            {
                _runs.Remove(oldest.Id);
            }

            _runs.Add(entry.Id, entry);
            snapshot = ToSnapshot(entry);
            return true;
        }
    }

    public RunSnapshot? Get(Guid id)
    {
        lock (_sync)
        {
            return _runs.TryGetValue(id, out var entry) ? ToSnapshot(entry) : null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var entry in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    CancelQueuedRun(entry);
                    continue;
                }

                await ExecuteRunAsync(entry, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _queue.Writer.TryComplete();

            while (_queue.Reader.TryRead(out var entry))
            {
                CancelQueuedRun(entry);
            }
        }
    }

    private void CancelQueuedRun(Entry entry)
    {
        lock (_sync)
        {
            entry.Status = RunStatus.Cancelled;
            entry.FinishedAt = DateTimeOffset.UtcNow;
        }
    }

    private async Task ExecuteRunAsync(Entry entry, CancellationToken stoppingToken)
    {
        using var activity = Activities.StartActivity("workflow.run");
        activity?.SetTag("agentry.run.id", entry.Id);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(_options.RunTimeoutSeconds));

        lock (_sync)
        {
            entry.Status = RunStatus.Running;
            entry.StartedAt = DateTimeOffset.UtcNow;
        }

        _logger.LogInformation("Starting workflow run {RunId}", entry.Id);

        try
        {
            var execution = await _executor.ExecuteAsync(entry.Id, entry.Task, deadline.Token);

            lock (_sync)
            {
                entry.Result = execution;
                entry.Status = execution.Attempt.Status switch
                {
                    WorkflowAttemptStatus.Completed => RunStatus.Completed,
                    WorkflowAttemptStatus.NeedsRework => RunStatus.NeedsRework,
                    WorkflowAttemptStatus.Exhausted => RunStatus.Exhausted,
                    _ => throw new InvalidOperationException("Unknown workflow attempt status."),
                };
            }
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested)
        {
            var status = stoppingToken.IsCancellationRequested ? RunStatus.Cancelled : RunStatus.TimedOut;
            activity?.SetStatus(ActivityStatusCode.Error, status.ToString());
            activity?.AddException(exception);
            _logger.LogWarning(exception, "Workflow run {RunId} ended with {Status}", entry.Id, status);

            lock (_sync)
            {
                entry.Status = status;
            }
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "workflow-failed");
            activity?.AddException(exception);
            _logger.LogError(exception, "Workflow run {RunId} failed", entry.Id);

            lock (_sync)
            {
                entry.Status = RunStatus.Failed;
                entry.FailureCode = "workflow-failed";
            }
        }
        finally
        {
            lock (_sync)
            {
                entry.FinishedAt = DateTimeOffset.UtcNow;
            }

            _logger.LogInformation("Workflow run {RunId} ended with {Status}", entry.Id, entry.Status);
        }
    }

    private static RunSnapshot ToSnapshot(Entry entry)
    {
        return new RunSnapshot(
            entry.Id, entry.Status, entry.CreatedAt, entry.StartedAt, entry.FinishedAt,
            entry.Result?.Branch, entry.Result?.Attempt, entry.FailureCode);
    }

    private sealed class Entry(Guid id, string task)
    {
        internal Guid Id { get; } = id;
        internal string Task { get; } = task;
        internal DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
        internal RunStatus Status { get; set; }
        internal DateTimeOffset? StartedAt { get; set; }
        internal DateTimeOffset? FinishedAt { get; set; }
        internal WorkflowExecution? Result { get; set; }
        internal string? FailureCode { get; set; }
    }
}
