using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Checkpointing;

namespace Agentry.Orchestration.Spike;

internal static class Program
{
    private static readonly JsonSerializerOptions CheckpointJsonOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<int> Main(string[] args)
    {
        if (args is ["graph"])
        {
            Console.WriteLine(DevTestValidateWorkflow.Build(ControlledRoles.Create("accepted")).ToMermaidString());
            return 0;
        }

        if (args is not [("run" or "checkpoint" or "resume"), _, _])
        {
            Console.Error.WriteLine("Usage: graph | <run|checkpoint|resume> <scenario> <new-or-existing-state-directory>");
            Console.Error.WriteLine("Scenarios: accepted, test-rework, validation-rework, exhausted, validation-exhausted, dependency-failure, approval, approval-rejected");
            Console.Error.WriteLine("Controlled engine experiment only. No live agents or real code artifacts.");
            return 2;
        }

        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            budget.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;

        try
        {
            return await ExecuteAsync(args[0], args[1], args[2], budget.Token);
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested)
        {
            Console.Error.WriteLine("Controlled run cancelled or its 30-second budget expired.");
            return 130;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"{exception.GetType().Name}: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static async Task<int> ExecuteAsync(
        string command,
        string scenario,
        string stateDirectory,
        CancellationToken cancellationToken)
    {
        bool isApproval = scenario is "approval" or "approval-rejected";
        Workflow workflow = isApproval
            ? ApprovalWorkflow.Build()
            : DevTestValidateWorkflow.Build(ControlledRoles.Create(scenario, blockTesting: command == "checkpoint"));
        string definitionRevision = isApproval
            ? "approval-v1/maf-1.28.0"
            : "dev-test-validate-v1/maf-1.28.0/max-attempts-3";
        string statePath = Path.GetFullPath(stateDirectory);
        string manifestPath = Path.Combine(statePath, "session.json");
        if (command != "resume" && Directory.Exists(statePath))
        {
            throw new InvalidOperationException("Use a new state directory for each run.");
        }

        SessionManifest manifest;
        if (command == "resume")
        {
            await using FileStream manifestFile = File.OpenRead(manifestPath);
            manifest = await JsonSerializer.DeserializeAsync<SessionManifest>(
                manifestFile, CheckpointJsonOptions, cancellationToken)
                ?? throw new InvalidOperationException("Missing session manifest.");
            if (manifest.Scenario != scenario)
            {
                throw new InvalidOperationException("Resume must use the original controlled scenario.");
            }

            if (manifest.DefinitionRevision != definitionRevision)
            {
                throw new InvalidOperationException("The saved definition revision is incompatible with this workflow.");
            }
        }
        else
        {
            Directory.CreateDirectory(statePath);
            manifest = new SessionManifest(Guid.NewGuid().ToString("N"), scenario, definitionRevision);
            await using FileStream manifestFile = new(manifestPath, FileMode.CreateNew);
            await JsonSerializer.SerializeAsync(manifestFile, manifest, CheckpointJsonOptions, cancellationToken);
        }

        using FileStream sessionLock = new(
            Path.Combine(statePath, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var checkpointStore = new FileSystemJsonCheckpointStore(
            new DirectoryInfo(Path.Combine(statePath, "checkpoints")));
        CheckpointManager checkpoints = CheckpointManager.CreateJson(checkpointStore, CheckpointJsonOptions);
        CheckpointInfo? checkpoint = command == "resume"
            ? await checkpoints.GetLatestCheckpointAsync(manifest.SessionId, cancellationToken)
                ?? throw new InvalidOperationException("No committed checkpoint exists for this session.")
            : null;

        Console.WriteLine($"CONTROLLED ENGINE EXPERIMENT: scenario={scenario}, session={manifest.SessionId}");
        await using StreamingRun run = checkpoint is null
            ? await InProcessExecution.RunStreamingAsync(
                workflow,
                new CycleState(manifest.SessionId, "Controlled development cycle; no real repository."),
                checkpoints,
                manifest.SessionId,
                cancellationToken)
            : await InProcessExecution.ResumeStreamingAsync(workflow, checkpoint, checkpoints, cancellationToken);

        return await ObserveAsync(run, command, scenario, cancellationToken);
    }

    private static async Task<int> ObserveAsync(
        StreamingRun run,
        string command,
        string scenario,
        CancellationToken cancellationToken)
    {
        object? result = null;
        int? exitCode = null;
        bool approvalRequested = false;
        await foreach (WorkflowEvent workflowEvent in run.WatchStreamAsync(cancellationToken))
        {
            switch (workflowEvent)
            {
                case ExecutorInvokedEvent invoked:
                    Console.WriteLine($"started: {invoked.ExecutorId}");
                    break;
                case ExecutorCompletedEvent completed:
                    Console.WriteLine($"completed: {completed.ExecutorId}");
                    break;
                case ExecutorFailedEvent failed:
                    Console.Error.WriteLine($"failed: {failed.ExecutorId}");
                    return 1;
                case WorkflowErrorEvent:
                    Console.Error.WriteLine("Workflow execution failed; no business result was accepted.");
                    return 1;
                case RequestInfoEvent request:
                    approvalRequested = true;
                    Console.WriteLine($"approval-request: {request.Request.RequestId}");
                    if (command != "checkpoint")
                    {
                        await run.SendResponseAsync(request.Request.CreateResponse(scenario != "approval-rejected"));
                    }
                    break;
                case SuperStepCompletedEvent step when command == "checkpoint"
                    && step.CompletionInfo?.Checkpoint is not null
                    && (scenario is not ("approval" or "approval-rejected") || approvalRequested):
                    await run.CancelRunAsync();
                    Console.WriteLine("Stopped after a committed superstep. Resume in a separate process.");
                    return 0;
                case WorkflowOutputEvent { Data: CycleResult output }:
                    result = output;
                    exitCode = output.Status == CycleStatus.Accepted ? 0 : 3;
                    break;
                case WorkflowOutputEvent { Data: ApprovalResult approvalOutput }:
                    result = approvalOutput;
                    exitCode = approvalOutput.Approved ? 0 : 3;
                    break;
            }
        }

        if (result is null || exitCode is null)
        {
            throw new InvalidOperationException("The workflow stopped without a terminal result.");
        }

        Console.WriteLine(JsonSerializer.Serialize(result, CheckpointJsonOptions));
        return exitCode.Value;
    }

    private sealed record SessionManifest(string SessionId, string Scenario, string DefinitionRevision);
}
