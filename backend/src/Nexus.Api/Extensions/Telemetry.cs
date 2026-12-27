using System.Diagnostics;
using Nexus.Application.Common;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Nexus.Api.Extensions;

/// <summary>
/// Sends traces and metrics to an OpenTelemetry collector if there is one. Which one is said by the standard
/// variable OTEL_EXPORTER_OTLP_ENDPOINT; without it nothing is collected and nothing is sent. The other OTEL_
/// variables work as OpenTelemetry describes them. Logs stay with Serilog.
/// </summary>
internal static class Telemetry
{
    internal const string EndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";

    private const string HealthPath = "/health";

    public static void AddTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration[EndpointVariable]))
        {
            return;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                configuration["OTEL_SERVICE_NAME"] ?? "nexus-api",
                serviceVersion: typeof(Telemetry).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing => tracing
                .SetSampler(new ParentBasedSampler(new WithoutIdleQueries()))
                .AddSource(NexusTelemetry.Name)
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments(HealthPath, StringComparison.Ordinal))
                .AddNpgsql()
                .AddOtlpExporter())
            .WithMetrics(metrics => metrics
                .AddMeter(NexusTelemetry.Name)
                .AddMeter("System.Runtime", "Npgsql")
                .AddAspNetCoreInstrumentation()
                .AddOtlpExporter());
    }

    /// <summary>
    /// The background jobs ask the database every few seconds whether there is work. Those queries belong to
    /// no request and to no piece of work, and would otherwise be most of what is recorded.
    /// </summary>
    private sealed class WithoutIdleQueries : Sampler
    {
        public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) => new(
            samplingParameters.Kind == ActivityKind.Client ? SamplingDecision.Drop : SamplingDecision.RecordAndSample);
    }
}
