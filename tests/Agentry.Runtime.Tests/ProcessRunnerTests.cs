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
}
