using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Agentry.Orchestration.Spike.Tests;

public sealed class CheckpointSessionTests
{
    [Fact]
    public async Task CheckpointSession_ShouldResumeWithoutRepeatingDevelopment_WhenStartedInAnotherProcess()
    {
        // Arrange
        string stateDirectory = Path.Combine(Path.GetTempPath(), "agentry-spike-tests", Guid.NewGuid().ToString("N"));

        try
        {
            // Act
            ProcessResult checkpoint = await RunProcessAsync("checkpoint", stateDirectory);
            ProcessResult resumed = await RunProcessAsync("resume", stateDirectory);

            // Assert
            Assert.True(checkpoint.ExitCode == 0, checkpoint.Output);
            Assert.Contains("completed: develop", checkpoint.Output);
            Assert.True(resumed.ExitCode == 0, resumed.Output);
            Assert.DoesNotContain("started: develop", resumed.Output);
            Assert.Contains("completed: test", resumed.Output);
            Assert.Contains("completed: validate", resumed.Output);
            Assert.Contains("\"Attempts\":1", resumed.Output);
        }
        finally
        {
            if (Directory.Exists(stateDirectory))
            {
                Directory.Delete(stateDirectory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("approval", 0, true)]
    [InlineData("approval-rejected", 3, false)]
    public async Task CheckpointSession_ShouldRestorePendingApproval_WhenStartedInAnotherProcess(
        string scenario, int expectedExitCode, bool expectedApproval)
    {
        // Arrange
        string stateDirectory = Path.Combine(Path.GetTempPath(), "agentry-spike-tests", Guid.NewGuid().ToString("N"));

        try
        {
            // Act
            ProcessResult checkpoint = await RunProcessAsync("checkpoint", stateDirectory, scenario);
            ProcessResult resumed = await RunProcessAsync("resume", stateDirectory, scenario);

            // Assert
            Assert.True(checkpoint.ExitCode == 0, checkpoint.Output);
            string originalRequest = Assert.Single(checkpoint.Output.Split('\n')
                .Select(line => line.Trim()), line => line.StartsWith("approval-request:", StringComparison.Ordinal));
            Assert.DoesNotContain("started: finish-approval", checkpoint.Output);
            Assert.True(resumed.ExitCode == expectedExitCode, resumed.Output);
            Assert.Contains(originalRequest, resumed.Output);
            Assert.Contains($"\"Approved\":{expectedApproval.ToString().ToLowerInvariant()}", resumed.Output);
            Assert.DoesNotContain("started: prepare-approval", resumed.Output);
        }
        finally
        {
            if (Directory.Exists(stateDirectory))
            {
                Directory.Delete(stateDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task CheckpointSession_ShouldRejectResume_WhenDefinitionRevisionChanges()
    {
        // Arrange
        string stateDirectory = Path.Combine(Path.GetTempPath(), "agentry-spike-tests", Guid.NewGuid().ToString("N"));

        try
        {
            ProcessResult checkpoint = await RunProcessAsync("checkpoint", stateDirectory);
            Assert.True(checkpoint.ExitCode == 0, checkpoint.Output);
            string manifestPath = Path.Combine(stateDirectory, "session.json");
            JsonNode manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!;
            manifest["DefinitionRevision"] = "different-definition";
            await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());

            // Act
            ProcessResult resumed = await RunProcessAsync("resume", stateDirectory);

            // Assert
            Assert.Equal(1, resumed.ExitCode);
            Assert.Contains("incompatible", resumed.Output);
            Assert.DoesNotContain("started:", resumed.Output);
        }
        finally
        {
            if (Directory.Exists(stateDirectory))
            {
                Directory.Delete(stateDirectory, recursive: true);
            }
        }
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string command, string stateDirectory, string scenario = "accepted")
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(typeof(DevTestValidateWorkflow).Assembly.Location);
        startInfo.ArgumentList.Add(command);
        startInfo.ArgumentList.Add(scenario);
        startInfo.ArgumentList.Add(stateDirectory);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The controlled experiment process did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            await process.WaitForExitAsync(timeout.Token);
            return new ProcessResult(process.ExitCode, await output + await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    private sealed record ProcessResult(int ExitCode, string Output);
}
