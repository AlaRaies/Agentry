using System.Security.Cryptography;
using System.Text;
using Agentry.Runtime.Configuration;
using Agentry.Runtime.Execution;
using Microsoft.Extensions.Options;

namespace Agentry.Runtime.Endpoints;

public static class WorkflowEndpoints
{
    public static void MapWorkflowEndpoints(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path == "/health")
            {
                await next(context);
                return;
            }

            var options = context.RequestServices.GetRequiredService<IOptions<RuntimeOptions>>().Value;
            var provided = context.Request.Headers["X-Agentry-Key"].ToString();
            var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(options.ApiKey));
            var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));

            if (!CryptographicOperations.FixedTimeEquals(expectedHash, providedHash))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next(context);
        });

        app.MapGet("/health", () => Results.Ok(new { Status = "healthy" }));
        app.MapPost("/workflows/software-development/runs", StartRun);
        app.MapGet("/runs/{id:guid}", (Guid id, RunCoordinator runs) =>
            runs.Get(id) is { } run ? Results.Ok(run) : Results.NotFound());
    }

    private static IResult StartRun(
        StartWorkflowRequest request, RunCoordinator runs, IOptions<RuntimeOptions> options)
    {
        if (string.IsNullOrWhiteSpace(request.Task) || request.Task.Length > 16000)
        {
            return Results.BadRequest(new { Error = "Provide a task between 1 and 16000 characters." });
        }

        if (!options.Value.EnableExecution)
        {
            return Results.Problem(
                "Workflow execution is disabled. Configure and explicitly enable the coding backend first.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return runs.TryStart(request.Task, out var run)
            ? Results.Accepted($"/runs/{run?.RunId}", run)
            : Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}

public sealed record StartWorkflowRequest(string Task);
