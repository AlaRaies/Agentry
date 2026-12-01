using Agentry.Runtime.Execution;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Agentry.Runtime;

internal static class ServiceDefaults
{
    internal static void AddServiceDefaults(this WebApplicationBuilder builder)
    {
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry()
                .WithTracing(tracing => tracing.AddSource(RunCoordinator.ActivitySourceName).AddOtlpExporter());
            builder.Logging.AddOpenTelemetry(logging => logging.AddOtlpExporter());
        }
    }
}
