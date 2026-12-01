using Agentry.Runtime.Providers.GitHubCopilot;
using Agentry.Runtime.Workspaces;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.GitHub.Copilot;
using Microsoft.Agents.ObjectModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class CopilotPromptAgentFactoryTests
{
    private const string UnknownToolDefinition = """
        kind: Prompt
        name: reviewer
        model:
          id: fusion
        instructions: Review the workspace.
        tools:
          - kind: function
            name: workspace_delete_everything
        """;

    private const string ModelessDefinition = """
        kind: Prompt
        name: reviewer
        instructions: Review the workspace.
        """;

    [TestMethod]
    [DataRow("developer.yaml", "developer")]
    [DataRow("tester.yaml", "tester")]
    [DataRow("validator.yaml", "validator")]
    public async Task CreateFromYamlAsync_ShouldCreateNamedCopilotAgent_WhenAShippedDefinitionIsLoaded(
        string definitionFile, string expectedName)
    {
        // Arrange
        using var tools = CreateWorkspaceTools();
        var factory = new CopilotPromptAgentFactory(Path.GetTempPath(), tools.CreateFunctions(), NullLoggerFactory.Instance);
        var yaml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Agents", definitionFile));

        // Act
        var agent = await factory.CreateFromYamlAsync(yaml);

        // Assert
        await using var copilotAgent = agent as GitHubCopilotAgent
            ?? throw new AssertFailedException("Expected a GitHub Copilot agent.");
        Assert.AreEqual(expectedName, copilotAgent.Name);
    }

    [TestMethod]
    [DataRow("developer.yaml", "workspace_write_file")]
    [DataRow("tester.yaml", "workspace_write_test_file")]
    [DataRow("validator.yaml", "workspace_write_review_report")]
    public async Task ShippedDefinitions_ShouldDeclareOnlyTheirRoleWriteFunction_WhenBoundToWorkspaceFunctions(
        string definitionFile, string expectedWriteFunction)
    {
        // Arrange
        using var tools = CreateWorkspaceTools();
        var factory = new ToolCapturingFactory(tools.CreateFunctions());
        var yaml = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Agents", definitionFile));

        // Act
        await factory.CreateFromYamlAsync(yaml);

        // Assert
        var declared = factory.DeclaredTools;
        var writeFunctions = declared.Select(tool => tool.Name).Where(name => name.Contains("_write_")).ToArray();
        CollectionAssert.AreEqual(new[] { expectedWriteFunction }, writeFunctions);
        Assert.IsTrue(declared.All(tool => tool is AIFunction), "Every declared tool must bind to a host function.");
    }

    [TestMethod]
    public async Task CreateFromYamlAsync_ShouldRejectDefinition_WhenItDeclaresAFunctionTheHostDoesNotProvide()
    {
        // Arrange
        using var tools = CreateWorkspaceTools();
        var factory = new CopilotPromptAgentFactory(Path.GetTempPath(), tools.CreateFunctions(), NullLoggerFactory.Instance);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => factory.CreateFromYamlAsync(UnknownToolDefinition));

        // Assert
        StringAssert.Contains(exception.Message, "workspace_delete_everything");
    }

    [TestMethod]
    public async Task CreateFromYamlAsync_ShouldRejectDefinition_WhenItDeclaresNoModel()
    {
        // Arrange
        var factory = new CopilotPromptAgentFactory(Path.GetTempPath(), [], NullLoggerFactory.Instance);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => factory.CreateFromYamlAsync(ModelessDefinition));

        // Assert
        StringAssert.Contains(exception.Message, "declares no model");
    }

    private static WorkspaceTools CreateWorkspaceTools()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var workspace = new GitWorkspace(root, "agentry/test", "HEAD", root);
        var commands = new ProcessRunner(
            Microsoft.Extensions.Options.Options.Create(new Configuration.RuntimeOptions()));
        return new WorkspaceTools(workspace, commands, NullLogger<WorkspaceTools>.Instance);
    }

    // Captures how MAF binds a definition's declared tools, without creating a model runtime.
    private sealed class ToolCapturingFactory(IList<AIFunction> functions) : PromptAgentFactory(null, null)
    {
        public IList<AITool> DeclaredTools { get; private set; } = [];

        public override async Task<AIAgent?> TryCreateAsync(
            GptComponentMetadata promptAgent, CancellationToken cancellationToken = default)
        {
            var options = await promptAgent.GetChatOptionsAsync(Engine, functions, cancellationToken);
            DeclaredTools = options?.Tools ?? [];
            return new ChatClientAgent(new UnusedChatClient());
        }
    }

    private sealed class UnusedChatClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
