using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Agentry.Runtime.Agents;

/// <summary>
/// Supplies the MAF <see cref="PromptAgentFactory"/> that turns declarative agent definitions
/// into agents for one run. The model provider is chosen at registration; the executor only
/// sees MAF abstractions.
/// </summary>
public interface IAgentFactoryProvider
{
    /// <summary>
    /// Creates a factory whose agents work in <paramref name="workingDirectory"/> and may only
    /// use host functions from <paramref name="functions"/> that their definition declares.
    /// Agents the factory creates may own resources; callers dispose them after the run.
    /// </summary>
    PromptAgentFactory Create(string workingDirectory, IList<AIFunction> functions);
}
