using System.Collections;
using System.Runtime.InteropServices;
using GitHub.Copilot;
using Microsoft.Extensions.AI;
using PermissionDecision = GitHub.Copilot.Rpc.PermissionDecision;

namespace Agentry.Runtime.Providers.GitHubCopilot;

/// <summary>
/// Host policy for Copilot runtimes: which runtime binary and environment the child process
/// gets, and which session capabilities and permissions an agent receives.
/// </summary>
internal static class CopilotHostPolicy
{
    private static readonly string[] HostSecretVariables =
    [
        "Runtime__ApiKey", "Parameters__agentry-api-key", "Parameters__agentry_api_key", "COPILOT_CLI_PATH",
    ];

    /// <summary>
    /// Uses the bundled runtime with the signed-in user. Host secrets and OpenTelemetry
    /// settings are removed so the child neither sees credentials nor exports to the host's collector.
    /// </summary>
    public static CopilotClientOptions CreateClientOptions(string workingDirectory)
    {
        var executable = OperatingSystem.IsWindows() ? "copilot.exe" : "copilot";
        var runtimePath = Path.Combine(
            AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", executable);
        var connection = RuntimeConnection.ForStdio(runtimePath);
        connection.Environment = CreateChildEnvironment();

        return new CopilotClientOptions
        {
            Mode = CopilotClientMode.CopilotCli,
            Connection = connection,
            WorkingDirectory = workingDirectory,
            UseLoggedInUser = true,
        };
    }

    /// <summary>
    /// Disables Copilot's own discovery, skills and built-in tools: the agent gets only the
    /// host functions it declared, and every other permission request is rejected.
    /// </summary>
    public static SessionConfig CreateSessionConfig(
        string model, string? instructions, IReadOnlyList<AIFunction> tools, string workingDirectory)
    {
        var toolNames = tools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);

        return new SessionConfig
        {
            Model = model,
            WorkingDirectory = workingDirectory,
            EnableConfigDiscovery = false,
            EnableSkills = false,
            EnableSessionStore = false,
            PluginDirectories = [],
            Tools = tools.Cast<AIFunctionDeclaration>().ToList(),
            AvailableTools = toolNames.ToList(),
            SystemMessage = string.IsNullOrWhiteSpace(instructions)
                ? null
                : new SystemMessageConfig { Mode = SystemMessageMode.Append, Content = instructions },
#pragma warning disable GHCP001 // The pinned SDK's permission response contract is experimental.
            OnPermissionRequest = (request, _) => Task.FromResult<PermissionDecision>(
                request.ManagedApprovalRequired is not true &&
                request is PermissionRequestCustomTool tool &&
                toolNames.Contains(tool.ToolName)
                    ? PermissionDecision.ApproveOnce()
                    : PermissionDecision.Reject("Only the declared host workspace tools are permitted.")),
#pragma warning restore GHCP001
        };
    }

    private static Dictionary<string, string> CreateChildEnvironment()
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

        foreach (var name in HostSecretVariables)
        {
            environment.Remove(name);
        }

        return environment;
    }
}
