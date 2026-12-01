using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace Agentry.Orchestration.Tests;

internal sealed class ControlledChatClient : IChatClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<StepOutcome>() },
    };

    private readonly Func<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> _respond;

    internal ControlledChatClient(Func<WorkflowStepContext, StepResult> respond)
        : this((messages, _, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = respond(ReadContext(messages));
            var message = new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(result, JsonOptions));
            return Task.FromResult(new ChatResponse(message));
        })
    {
    }

    internal ControlledChatClient(
        Func<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> respond)
    {
        _respond = respond;
    }

    internal bool IsDisposed { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return _respond(messages, options, cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("These controlled tests exercise non-streaming agent invocation.");
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        IsDisposed = true;
    }

    internal static WorkflowStepContext ReadContext(IEnumerable<ChatMessage> messages)
    {
        var text = messages.Last(message => message.Role == ChatRole.User).Text;
        var jsonStart = text.IndexOf('{');

        return JsonSerializer.Deserialize<WorkflowStepContext>(text[jsonStart..], JsonOptions)
            ?? throw new InvalidOperationException("The workflow supplied no step context.");
    }
}
