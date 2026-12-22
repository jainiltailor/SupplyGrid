using System.Diagnostics;
using System.Diagnostics.Metrics;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace SupplyGrid.Api.Monitoring;

// Logs, traces and metrics in the OpenTelemetry standard, so any compatible tool can show them. Locally that
// is the free Aspire dashboard started by docker compose. A deployed app can send the same data to Azure.
public static class TelemetrySetup
{
    public const string SourceName = "SupplyGrid";

    // Traces and metrics written by SupplyGrid's own code, such as the background worker.
    public static readonly ActivitySource Activities = new(SourceName);
    public static readonly Meter Meter = new(SourceName);

    // The standard OpenTelemetry setting for where to send the data. Without it, nothing is sent.
    public const string EndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static void AddTelemetry(this IHostApplicationBuilder builder, string serviceName)
    {
        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddSource(SourceName)
                .AddAspNetCoreInstrumentation(options =>
                    // Docker checks /health every few seconds; tracing that would hide the real requests.
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddSqlClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter(SourceName)
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation())
            .WithLogging(logging => { }, options =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = true;
            });

        if (!string.IsNullOrWhiteSpace(builder.Configuration[EndpointSetting]))
        {
            telemetry.UseOtlpExporter();
        }
    }
}
