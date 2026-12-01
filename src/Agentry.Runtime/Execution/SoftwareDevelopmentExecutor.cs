using System.Text.Json;
using Agentry.Orchestration;
using Agentry.Orchestration.Workflows;
using Agentry.Runtime.Agents;
using Agentry.Runtime.Workspaces;
using Microsoft.Agents.AI;

namespace Agentry.Runtime.Execution;

/// <summary>
/// Runs the Dev, Test and Validate workflow in an isolated worktree with agents loaded from
/// declarative definitions. The model provider is hidden behind <see cref="IAgentFactoryProvider"/>.
/// </summary>
public sealed class SoftwareDevelopmentExecutor(
    GitWorkspaceFactory workspaces,
    ProcessRunner commands,
    IAgentFactoryProvider agentFactories,
    ILoggerFactory loggerFactory,
    ILogger<SoftwareDevelopmentExecutor> logger) : IWorkflowExecutor
{
    private static readonly string DefinitionsDirectory = Path.Combine(AppContext.BaseDirectory, "Agents");

    public async Task<WorkflowExecution> ExecuteAsync(Guid runId, string task, CancellationToken cancellationToken)
    {
        var workspace = await workspaces.CreateAsync(runId, cancellationToken);
        logger.LogInformation("Prepared branch {Branch} for run {RunId}", workspace.Branch, runId);
        using var tools = new WorkspaceTools(workspace, commands, loggerFactory.CreateLogger<WorkspaceTools>());
        var factory = agentFactories.Create(workspace.Path, tools.CreateFunctions());

        await using var developer = await LoadAgentAsync(factory, "developer.yaml", cancellationToken);
        await using var tester = await LoadAgentAsync(factory, "tester.yaml", cancellationToken);
        await using var validator = await LoadAgentAsync(factory, "validator.yaml", cancellationToken);

        // The developer needs the reviewer's feedback; the tester and validator get only artifact
        // references so they judge the code and evidence instead of the previous agent's claims.
        using var developStep = new WorkflowAgent(developer.Agent, handoff: HandoffView.Full);
        using var testStep = new WorkflowAgent(tester.Agent, handoff: HandoffView.ArtifactsOnly);
        using var validateStep = new WorkflowAgent(
            validator.Agent,
            response => tools.RequireReviewReport(WorkflowAgent.ReadResult(response)),
            HandoffView.ArtifactsOnly);

        var workflow = SoftwareDevelopmentWorkflow.Create(developStep, testStep, validateStep);
        var attempt = await workflow.ExecuteAsync(new WorkflowInput(task), cancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(workspace.EvidencePath, "attempt.json"), JsonSerializer.Serialize(attempt), cancellationToken);
        return new WorkflowExecution(attempt, workspace.Branch);
    }

    private async Task<RunAgent> LoadAgentAsync(
        PromptAgentFactory factory, string definitionFile, CancellationToken cancellationToken)
    {
        var yaml = await File.ReadAllTextAsync(Path.Combine(DefinitionsDirectory, definitionFile), cancellationToken);
        var agent = await factory.CreateFromYamlAsync(yaml, cancellationToken);
        logger.LogInformation("Created agent {Agent} from {Definition}", agent.Name, definitionFile);
        return new RunAgent(agent);
    }

    // Adds MAF's agent telemetry and owns the provider agent, which may hold a model runtime.
    private sealed class RunAgent(AIAgent inner) : IAsyncDisposable
    {
        private readonly OpenTelemetryAgent _instrumented = new(inner, RunCoordinator.ActivitySourceName);

        public AIAgent Agent => _instrumented;

        public async ValueTask DisposeAsync()
        {
            _instrumented.Dispose();

            if (inner is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync();
            }
            else if (inner is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
