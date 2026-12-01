using GitHub.Copilot;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.GitHub.Copilot;
using Microsoft.Agents.ObjectModel;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Providers.GitHubCopilot;

/// <summary>
/// Creates <see cref="GitHubCopilotAgent"/> instances from MAF declarative prompt agents,
/// mirroring MAF's ChatClientPromptAgentFactory for a provider that has no IChatClient.
/// Each agent owns its Copilot client, so disposing the agent stops its runtime.
/// </summary>
public sealed class CopilotPromptAgentFactory : PromptAgentFactory
{
    private readonly string _workingDirectory;
    private readonly IList<AIFunction> _functions;
    private readonly ILoggerFactory _loggerFactory;

    public CopilotPromptAgentFactory(
        string workingDirectory, IList<AIFunction> functions, ILoggerFactory loggerFactory)
        : base(engine: null, configuration: null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _workingDirectory = workingDirectory;
        _functions = functions;
        _loggerFactory = loggerFactory;
    }

    public override async Task<AIAgent?> TryCreateAsync(
        GptComponentMetadata promptAgent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(promptAgent);

        InitializeConfigurationVariables(promptAgent);
        var options = await promptAgent.GetChatOptionsAsync(Engine, _functions, cancellationToken)
            ?? throw new InvalidOperationException($"Agent '{promptAgent.Name}' declares no model.");

        if (string.IsNullOrWhiteSpace(options.ModelId))
        {
            throw new InvalidOperationException($"Agent '{promptAgent.Name}' declares no model id.");
        }

        var tools = RequireHostFunctions(promptAgent.Name, options.Tools);
        var session = CopilotHostPolicy.CreateSessionConfig(options.ModelId, options.Instructions, tools, _workingDirectory);
        var client = new CopilotClient(CopilotHostPolicy.CreateClientOptions(_workingDirectory));

        return new GitHubCopilotAgent(
            client,
            session,
            ownsClient: true,
            name: promptAgent.Name,
            description: promptAgent.Description,
            loggerFactory: _loggerFactory);
    }

    // MAF turns a declared function without a matching host function into a bare declaration,
    // which would surface only when the model calls it; fail at creation instead.
    private static List<AIFunction> RequireHostFunctions(string? agentName, IList<AITool>? tools)
    {
        var functions = new List<AIFunction>();

        foreach (var tool in tools ?? [])
        {
            if (tool is not AIFunction function)
            {
                throw new InvalidOperationException(
                    $"Agent '{agentName}' declares tool '{tool.Name}', which the host does not provide.");
            }

            functions.Add(function);
        }

        return functions;
    }
}
