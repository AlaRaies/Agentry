using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Agentry.Runtime.Configuration;
using Agentry.Runtime.Execution;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class WorkflowEndpointsTests
{
    private const string TestKey = "controlled-test-key-not-a-real-credential";

    [TestMethod]
    public async Task StartRun_ShouldRejectUnauthenticatedRequests_WhenNoAccessKeyIsProvided()
    {
        // Arrange
        await using var application = CreateApplication(false);
        using var client = application.CreateClient();

        // Act
        using var response = await client.PostAsJsonAsync("/workflows/software-development/runs", new { task = "Task." });

        // Assert
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task StartRun_ShouldRefuseLiveExecution_WhenItHasNotBeenExplicitlyEnabled()
    {
        // Arrange
        await using var application = CreateApplication(false);
        using var client = application.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agentry-Key", TestKey);

        // Act
        using var response = await client.PostAsJsonAsync("/workflows/software-development/runs", new { task = "Task." });

        // Assert
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    public async Task StartRun_ShouldReturnAnInspectableRun_WhenAControlledExecutorIsConfigured()
    {
        // Arrange
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource<WorkflowExecution>(TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new ControlledExecutor(async (_, _, cancellationToken) =>
        {
            entered.TrySetResult();
            return await blocked.Task.WaitAsync(cancellationToken);
        });
        await using var application = CreateApplication(true, executor);
        using var client = application.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agentry-Key", TestKey);

        // Act
        using var started = await client.PostAsJsonAsync("/workflows/software-development/runs", new { task = "Controlled task." });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var inspected = await client.GetAsync(started.Headers.Location);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter());
        var status = await inspected.Content.ReadFromJsonAsync<RunSnapshot>(json);

        // Assert
        Assert.AreEqual(HttpStatusCode.Accepted, started.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, inspected.StatusCode);
        Assert.IsNotNull(status);
        Assert.AreEqual(RunStatus.Running, status.Status);
        Assert.IsNull(status.Attempt);
    }

    private static WebApplicationFactory<Program> CreateApplication(bool enabled, IWorkflowExecutor? executor = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.PostConfigure<RuntimeOptions>(options =>
                {
                    options.ApiKey = TestKey;
                    options.RepositoryPath = Path.GetTempPath();
                    options.DataPath = Path.Combine(Path.GetTempPath(), "agentry-controlled-tests");
                    options.EnableExecution = enabled;
                });
                services.RemoveAll<IWorkflowExecutor>();
                services.AddSingleton(executor ?? new ControlledExecutor((_, _, _) =>
                    throw new AssertFailedException("No live backend may run during API tests.")));
            });
        });
    }
}
