using Agentry.Runtime.Configuration;
using Agentry.Runtime.Workspaces;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class ProcessRunnerTests
{
    [TestMethod]
    public async Task RunAsync_ShouldAvoidStartingAProcess_WhenCancellationWasAlreadyRequested()
    {
        // Arrange
        var commands = new ProcessRunner(Options.Create(new RuntimeOptions()));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var execution = commands.RunAsync(
            "agentry-process-must-not-be-resolved", [], Path.GetTempPath(), cancellation.Token);

        // Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => execution);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task RunAsync_ShouldOmitTelemetrySettings_WhenStartingAChildProcess()
    {
        // Arrange
        var commands = new ProcessRunner(Options.Create(new RuntimeOptions()));
        var original = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME");
        Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", "agentry-runtime");

        try
        {
            // Act
            var result = OperatingSystem.IsWindows()
                ? await commands.RunAsync("cmd", ["/c", "echo [%OTEL_SERVICE_NAME%]"], Path.GetTempPath(),
                    CancellationToken.None)
                : await commands.RunAsync("sh", ["-c", "echo \"[$OTEL_SERVICE_NAME]\""], Path.GetTempPath(),
                    CancellationToken.None);

            // Assert
            Assert.AreEqual(0, result.ExitCode, result.Error);
            Assert.IsFalse(result.Output.Contains("agentry-runtime", StringComparison.Ordinal), result.Output);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", original);
        }
    }
}
