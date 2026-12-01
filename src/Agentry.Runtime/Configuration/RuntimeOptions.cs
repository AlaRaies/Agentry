namespace Agentry.Runtime.Configuration;

public sealed class RuntimeOptions
{
    public string ApiKey { get; set; } = "";

    public bool EnableExecution { get; set; }

    public string RepositoryPath { get; set; } = "";

    public string DataPath { get; set; } = "";

    public string DeveloperModel { get; set; } = "fusion";

    public string TesterModel { get; set; } = "fusion";

    public string ValidatorModel { get; set; } = "fusion";

    public int QueueCapacity { get; set; } = 4;

    public int RetainedRuns { get; set; } = 20;

    public int RunTimeoutSeconds { get; set; } = 900;

    public int ToolTimeoutSeconds { get; set; } = 120;
}
