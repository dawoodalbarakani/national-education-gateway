using Microsoft.Extensions.Logging;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Neg.Api.Observability;

public static class ObservabilityRegistration
{
    public static WebApplicationBuilder AddNegObservability(this WebApplicationBuilder builder)
    {
        var serviceName = builder.Configuration["OpenTelemetry:ServiceName"];
        if (string.IsNullOrWhiteSpace(serviceName)) serviceName = "neg-api";
        var endpointSetting = builder.Configuration["OpenTelemetry:Otlp:Endpoint"];
        Uri? endpoint = null;
        if (!string.IsNullOrWhiteSpace(endpointSetting)
            && !Uri.TryCreate(endpointSetting, UriKind.Absolute, out endpoint))
            throw new InvalidOperationException("OpenTelemetry:Otlp:Endpoint must be an absolute URI.");
        var protocol = string.Equals(builder.Configuration["OpenTelemetry:Otlp:Protocol"], "http/protobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf : OtlpExportProtocol.Grpc;

        builder.Services.AddSingleton<ReportingTelemetry>();
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName: serviceName, serviceVersion: "1.0.0"))
            .WithTracing(tracing =>
            {
                tracing.AddSource(ReportingTelemetry.ActivitySourceName);
                if (endpoint is { } traceEndpoint)
                    tracing.AddOtlpExporter(options => Configure(options, traceEndpoint, protocol));
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(ReportingTelemetry.MeterName).AddRuntimeInstrumentation();
                if (endpoint is { } metricsEndpoint)
                    metrics.AddOtlpExporter(options => Configure(options, metricsEndpoint, protocol));
            });

        if (endpoint is { } logEndpoint)
        {
            builder.Logging.AddOpenTelemetry(options =>
            {
                options.IncludeFormattedMessage = false;
                options.IncludeScopes = false;
                options.ParseStateValues = false;
                options.AddOtlpExporter(exporter => Configure(exporter, logEndpoint, protocol));
            });
            builder.Logging.AddFilter<OpenTelemetryLoggerProvider>(
                "Neg.Api.Observability.ReportingTelemetry", LogLevel.Information);
        }
        return builder;
    }

    private static void Configure(OtlpExporterOptions options, Uri endpoint, OtlpExportProtocol protocol)
    {
        options.Endpoint = endpoint;
        options.Protocol = protocol;
    }
}
