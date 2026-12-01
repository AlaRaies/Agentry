var builder = DistributedApplication.CreateBuilder(args);

var apiKey = builder.AddParameter(
    "agentry-api-key",
    new GenerateParameterDefault { MinLength = 48 },
    secret: true,
    persist: true);
var repository = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));

var runtime = builder.AddDotnetProject("agentry-runtime", @"..\Agentry.Runtime\Agentry.Runtime.csproj")
    .WithEnvironment("Runtime__ApiKey", apiKey)
    .WithEnvironment("Runtime__RepositoryPath", repository)
    .WithEnvironment("Runtime__DataPath", Path.Combine(repository, ".agentry"))
    .WithHttpHealthCheck("/health");

string[] settings =
[
    "EnableExecution", "DeveloperModel", "TesterModel", "ValidatorModel",
    "QueueCapacity", "RetainedRuns", "RunTimeoutSeconds", "ToolTimeoutSeconds",
];

foreach (var setting in settings)
{
    if (builder.Configuration[$"Runtime:{setting}"] is { } value)
    {
        runtime.WithEnvironment($"Runtime__{setting}", value);
    }
}

builder.Build().Run();
