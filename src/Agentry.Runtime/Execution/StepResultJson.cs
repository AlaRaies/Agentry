using System.Text.Json;
using System.Text.Json.Serialization;
using Agentry.Orchestration;

namespace Agentry.Runtime.Execution;

internal static class StepResultJson
{
    internal static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<StepOutcome>(allowIntegerValues: false) },
    };
}
