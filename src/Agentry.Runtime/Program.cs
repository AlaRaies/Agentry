using System.Text.Json.Serialization;
using Agentry.Runtime;
using Agentry.Runtime.Configuration;
using Agentry.Runtime.Endpoints;
using Agentry.Runtime.Execution;
using Agentry.Runtime.Workspaces;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 65536);
builder.AddServiceDefaults();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOptions<RuntimeOptions>()
    .BindConfiguration("Runtime")
    .Validate(options => !string.IsNullOrWhiteSpace(options.ApiKey) && options.ApiKey.Length >= 32,
        "Configure Runtime:ApiKey using host secret configuration (at least 32 characters).")
    .Validate(options => !string.IsNullOrWhiteSpace(options.DeveloperModel) &&
        !string.IsNullOrWhiteSpace(options.TesterModel) && !string.IsNullOrWhiteSpace(options.ValidatorModel),
        "Configure a model for each coding role.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.RepositoryPath) && !string.IsNullOrWhiteSpace(options.DataPath),
        "Configure the allowed repository and private data paths.")
    .Validate(options => options.QueueCapacity is >= 1 and <= 16 && options.RetainedRuns is >= 2 and <= 100,
        "QueueCapacity must be 1..16 and RetainedRuns 2..100.")
    .Validate(options => options.RunTimeoutSeconds is >= 1 and <= 3600 && options.ToolTimeoutSeconds is >= 1 and <= 300,
        "RunTimeoutSeconds must be 1..3600 and ToolTimeoutSeconds 1..300.")
    .ValidateOnStart();
builder.Services.AddSingleton<ProcessRunner>();
builder.Services.AddSingleton<GitWorkspaceFactory>();
builder.Services.AddSingleton<IWorkflowExecutor, CopilotWorkflowExecutor>();
builder.Services.AddSingleton<RunCoordinator>();
builder.Services.AddHostedService(services => services.GetRequiredService<RunCoordinator>());
var app = builder.Build();
app.MapWorkflowEndpoints();
app.Run();

public partial class Program;
