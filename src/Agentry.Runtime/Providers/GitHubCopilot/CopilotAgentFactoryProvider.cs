using Agentry.Runtime.Agents;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Providers.GitHubCopilot;

public sealed class CopilotAgentFactoryProvider(ILoggerFactory loggerFactory) : IAgentFactoryProvider
{
    public PromptAgentFactory Create(string workingDirectory, IList<AIFunction> functions)
    {
        return new CopilotPromptAgentFactory(workingDirectory, functions, loggerFactory);
    }
}
