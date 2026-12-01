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
    ILogger<CopilotWorkflowExecutor> logger,
    ILogger<WorkspaceTools> toolLogger) : IWorkflowExecutor
{
    private const string ConventionsPath = ".github/copilot-instructions.md";
    private const int MaxConventionsBytes = 16384;

    public async Task<WorkflowExecution> ExecuteAsync(Guid runId, string task, CancellationToken cancellationToken)
    {
        var workspace = await workspaces.CreateAsync(runId, cancellationToken);
        logger.LogInformation("Prepared branch {Branch} for run {RunId}", workspace.Branch, runId);
        using var tools = new WorkspaceTools(workspace, commands, toolLogger);
        await using var client = new CopilotClient(CreateClientOptions(workspace));
        await client.StartAsync(cancellationToken);
        var conventions = await ReadRepositoryConventionsAsync(workspace.Path, cancellationToken);
        logger.LogInformation("Repository conventions {Status} for run {RunId}",
            conventions is null ? "not found" : $"loaded from {ConventionsPath}", runId);
        var definitions = SoftwareDevelopmentAgents.Define(
            options.Value.DeveloperModel, options.Value.TesterModel, options.Value.ValidatorModel, conventions);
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
                bindings.Add(definition.Name, CreateBinding(definition.Name, agent, tools));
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

    // The developer needs reviewer feedback; the tester and validator get only references
    // so they judge the code and evidence instead of the previous agent's claims.
    private static WorkflowAgent CreateBinding(string role, GitHubCopilotAgent agent, WorkspaceTools tools)
    {
        return role switch
        {
            "develop" => new WorkflowAgent(agent, ReadBoundedResult, HandoffView.Full),
            "test" => new WorkflowAgent(agent, ReadBoundedResult, HandoffView.ArtifactsOnly),
            "validate" => new WorkflowAgent(
                agent,
                response => RequireReviewReport(ReadBoundedResult(response), tools.TakeReviewReports()),
                HandoffView.ArtifactsOnly),
            _ => throw new ArgumentException("Unknown coding role.", nameof(role)),
        };
    }

    /// <summary>
    /// Rejects an approval that is not backed by a review report written by the host tool
    /// during the same validator invocation.
    /// </summary>
    public static StepResult RequireReviewReport(StepResult result, IReadOnlyList<string> writtenReports)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(writtenReports);

        if (result.Outcome != StepOutcome.Completed ||
            result.ArtifactLinks.Any(link => writtenReports.Contains(link, StringComparer.Ordinal)))
        {
            return result;
        }

        throw new InvalidOperationException(
            $"The validator approved without referencing a review report written in this invocation " +
            $"({writtenReports.Count} written, {result.ArtifactLinks.Count} artifact links returned).");
    }

    public static async Task<string?> ReadRepositoryConventionsAsync(
        string workspacePath, CancellationToken cancellationToken)
    {
        var file = new FileInfo(Path.Combine(workspacePath, ConventionsPath));

        if (!file.Exists)
        {
            return null;
        }

        if (file.Length > MaxConventionsBytes)
        {
            throw new InvalidOperationException(
                $"{ConventionsPath} is {file.Length} bytes; the limit is {MaxConventionsBytes} bytes.");
        }

        return await File.ReadAllTextAsync(file.FullName, cancellationToken);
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
