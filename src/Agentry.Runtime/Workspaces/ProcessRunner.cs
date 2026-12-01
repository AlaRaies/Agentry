using System.Diagnostics;
using System.Text;
using Agentry.Runtime.Configuration;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Workspaces;

public sealed record CommandResult(int ExitCode, string Output, string Error);

public sealed class ProcessRunner(IOptions<RuntimeOptions> options)
{
    public async Task<CommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string directory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.Value.ToolTimeoutSeconds));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = directory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            },
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        process.StartInfo.Environment.Remove("Runtime__ApiKey");
        process.StartInfo.Environment.Remove("Parameters__agentry-api-key");
        process.StartInfo.Environment.Remove("Parameters__agentry_api_key");

        // Child tools such as test hosts would otherwise export telemetry as this runtime.
        foreach (var name in process.StartInfo.Environment.Keys
                     .Where(name => name.StartsWith("OTEL_", StringComparison.OrdinalIgnoreCase))
                     .ToList())
        {
            process.StartInfo.Environment.Remove(name);
        }
        process.StartInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        process.StartInfo.Environment["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"] = "true";
        process.Start();
        var output = ReadBoundedAsync(process.StandardOutput, deadline.Token);
        var error = ReadBoundedAsync(process.StandardError, deadline.Token);

        try
        {
            await process.WaitForExitAsync(deadline.Token);
            return new CommandResult(process.ExitCode, await output, await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }

            try
            {
                await Task.WhenAll(output, error);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
            }
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        const int limit = 32768;
        var text = new StringBuilder();
        var buffer = new char[1024];
        var truncated = false;
        int count;

        while ((count = await reader.ReadAsync(buffer, cancellationToken)) != 0)
        {
            var remaining = limit - text.Length;
            text.Append(buffer, 0, Math.Min(count, remaining));
            truncated |= count > remaining;
        }

        return truncated ? text + "\n[output truncated]" : text.ToString();
    }
}
