using System.Collections;
using System.Runtime.InteropServices;
using System.Text.Json;
using Agentry.Orchestration;
using Agentry.Orchestration.Agents;
using Agentry.Orchestration.Workflows;
using Agentry.Runtime.Configuration;
using Agentry.Runtime.Workspaces;
using GitHub.Copilot;
using Microsoft.Agents.AI.GitHub.Copilot;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using PermissionDecision = GitHub.Copilot.Rpc.PermissionDecision;

namespace Agentry.Runtime.Execution;

public sealed class CopilotWorkflowExecutor(
    GitWorkspaceFactory workspaces,
    ProcessRunner commands,
    IOptions<RuntimeOptions> options,
    ILogger<CopilotWorkflowExecutor> logger) : IWorkflowExecutor
{
    public async Task<WorkflowExecution> ExecuteAsync(Guid runId, string task, CancellationToken cancellationToken)
    {
        var workspace = await workspaces.CreateAsync(runId, cancellationToken);
        logger.LogInformation("Prepared branch {Branch} for run {RunId}", workspace.Branch, runId);
        using var tools = new WorkspaceTools(workspace, commands);
        await using var client = new CopilotClient(CreateClientOptions(workspace));
        await client.StartAsync(cancellationToken);
        var definitions = SoftwareDevelopmentAgents.Define(
            options.Value.DeveloperModel, options.Value.TesterModel, options.Value.ValidatorModel);
        var agents = new List<GitHubCopilotAgent>();
        var bindings = new Dictionary<string, WorkflowAgent>(StringComparer.Ordinal);

        try
        {
            foreach (var definition in definitions)
            {
                var roleTools = tools.ForRole(definition.Name);
                var configuration = CreateSessionConfig(definition, roleTools, workspace.Path);
                var agent = new GitHubCopilotAgent(client, configuration, name: definition.Name);
                agents.Add(agent);
                bindings.Add(definition.Name, new WorkflowAgent(agent, ReadBoundedResult));
            }

            var workflow = SoftwareDevelopmentWorkflow.Create(bindings["develop"], bindings["test"], bindings["validate"]);
            var attempt = await workflow.ExecuteAsync(new WorkflowInput(task), cancellationToken);
            await File.WriteAllTextAsync(
                Path.Combine(workspace.EvidencePath, "attempt.json"),
                JsonSerializer.Serialize(attempt),
                cancellationToken);
            return new WorkflowExecution(attempt, workspace.Branch);
        }
        finally
        {
            foreach (var binding in bindings.Values)
            {
                binding.Dispose();
            }

            foreach (var agent in agents)
            {
                await agent.DisposeAsync();
            }
        }
    }

    public static CopilotClientOptions CreateClientOptions(GitWorkspace workspace)
    {
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            var name = (string)variable.Key;

            if (name.StartsWith("OTEL_", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("COPILOT_OTEL_", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            environment[name] = variable.Value?.ToString() ?? string.Empty;
        }

        environment.Remove("Runtime__ApiKey");
        environment.Remove("Parameters__agentry-api-key");
        environment.Remove("Parameters__agentry_api_key");
        environment.Remove("COPILOT_CLI_PATH");
        var executable = OperatingSystem.IsWindows() ? "copilot.exe" : "copilot";
        var runtimePath = Path.Combine(
            AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", executable);
        var connection = RuntimeConnection.ForStdio(runtimePath);
        connection.Environment = environment;

        return new CopilotClientOptions
        {
            Mode = CopilotClientMode.CopilotCli,
            Connection = connection,
            WorkingDirectory = workspace.Path,
            UseLoggedInUser = true,
        };
    }

    public static SessionConfig CreateSessionConfig(
        AgentDefinition definition, IReadOnlyList<AIFunction> tools, string workingDirectory)
    {
        var toolNames = tools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);

        return new SessionConfig
        {
            Model = definition.Model,
            WorkingDirectory = workingDirectory,
            EnableConfigDiscovery = false,
            EnableSkills = false,
            EnableSessionStore = false,
            PluginDirectories = [],
            Tools = tools.Cast<AIFunctionDeclaration>().ToList(),
            AvailableTools = toolNames.ToList(),
            SystemMessage = new SystemMessageConfig
            {
                Mode = SystemMessageMode.Append,
                Content = definition.Instructions,
            },
#pragma warning disable GHCP001 // The pinned SDK's permission response contract is experimental.
            OnPermissionRequest = (request, _) => Task.FromResult<PermissionDecision>(
                request.ManagedApprovalRequired is not true &&
                request is PermissionRequestCustomTool tool &&
                toolNames.Contains(tool.ToolName)
                    ? PermissionDecision.ApproveOnce()
                    : PermissionDecision.Reject("Only the assigned host workspace tools are permitted.")),
#pragma warning restore GHCP001
        };
    }

    // Tool-using agents emit progress messages before their answer, and AgentResponse.Text
    // concatenates all of them, so only the final text message carries the step result.
    public static StepResult ReadBoundedResult(Microsoft.Agents.AI.AgentResponse response)
    {
        var finalText = response.Messages.LastOrDefault(message => !string.IsNullOrWhiteSpace(message.Text))?.Text
            ?? throw new InvalidOperationException(
                $"The agent returned no text message ({response.Messages.Count} messages).");

        if (finalText.Length > 65536)
        {
            throw new InvalidOperationException(
                $"The step result exceeded its size limit ({finalText.Length} characters).");
        }

        try
        {
            return JsonSerializer.Deserialize<StepResult>(finalText, StepResultJson.Options)
                ?? throw new InvalidOperationException("The agent returned a null step result.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"The agent's final message is not a JSON step result " +
                $"({response.Messages.Count} messages, final message {finalText.Length} characters).",
                exception);
        }
    }
}
