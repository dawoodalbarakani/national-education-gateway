using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace Neg.Api.Observability;

public sealed class ReportingTelemetry : IDisposable
{
    public const string ActivitySourceName = "Neg.Api.Reporting";
    public const string MeterName = "Neg.Api.Reporting";
    public static ActivitySource ActivitySource { get; } = new(ActivitySourceName, "1.0.0");

    private readonly Meter _meter = new(MeterName, "1.0.0");
    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;
    private readonly ILogger<ReportingTelemetry> _logger;

    public ReportingTelemetry(ILogger<ReportingTelemetry> logger)
    {
        _logger = logger;
        _requests = _meter.CreateCounter<long>("neg.reports.requests", description: "Completed aggregate reports.");
        _duration = _meter.CreateHistogram<double>("neg.reports.duration", "ms", "Aggregate report generation duration.");
    }

    public void Record(string reportType, string outcome, TimeSpan elapsed)
    {
        var tags = new TagList
        {
            { "report.type", reportType },
            { "report.outcome", outcome }
        };
        _requests.Add(1, tags);
        _duration.Record(elapsed.TotalMilliseconds, tags);
        _logger.LogInformation("Aggregate report completed. Type={ReportType}; Outcome={Outcome}", reportType, outcome);
    }

    public void Dispose() => _meter.Dispose();
}
