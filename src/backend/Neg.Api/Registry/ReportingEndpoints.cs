using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Observability;
using Neg.Api.Authorization;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class ReportingEndpoints
{
    private const int MaximumPeriodDays = 90;
    private const int MinimumPublishedCohort = 5;

    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var national = endpoints.MapGroup("/api/v1/reports/national")
            .WithTags("Aggregate Reporting")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));
        national.MapGet("/registry", GetNationalRegistryReportAsync)
            .WithName("GetNationalRegistryReport")
            .WithSummary("Returns national registry aggregates and audit trends without exposing audit subjects.");

        var institution = endpoints.MapGroup("/api/v1/institutions/{institutionId:guid}/reports")
            .WithTags("Institution Aggregate Reporting")
            .RequireAuthorization(policy => policy.RequireRole("InstitutionAdministrator"));
        institution.MapGet("/workforce", GetInstitutionWorkforceReportAsync)
            .WithName("GetInstitutionWorkforceReport")
            .WithSummary("Returns aggregate membership indicators within the middleware-verified institution tenant.");
        return endpoints;
    }

    private static async Task<IResult> GetNationalRegistryReportAsync(
        DateOnly? from, DateOnly? to, NegDbContext database, ReportingTelemetry telemetry, CancellationToken ct)
    {
        if (!TryResolvePeriod(from, to, out var period))
        {
            telemetry.Record("national_registry", "invalid_period", TimeSpan.Zero);
            return Results.BadRequest(new { error = "invalid_reporting_period", maximumDays = MaximumPeriodDays });
        }

        using var activity = ReportingTelemetry.ActivitySource.StartActivity("report.national_registry", ActivityKind.Internal);
        activity?.SetTag("neg.report.type", "national_registry");
        var started = Stopwatch.GetTimestamp();
        var ministries = database.MinistryAuthorities.AsNoTracking();
        var units = database.AdministrativeUnits.AsNoTracking();
        var institutions = database.EducationalInstitutions.AsNoTracking();
        var startUtc = ToUtcStart(period.From);
        var endUtc = ToUtcStart(period.To.AddDays(1));
        var audit = database.RegistryAuditEvents.AsNoTracking()
            .Where(item => item.OccurredAt >= startUtc && item.OccurredAt < endUtc);

        var ministryTotal = await ministries.CountAsync(ct);
        var ministryActive = await ministries.CountAsync(item => item.Status == RegistryStatus.Active, ct);
        var unitTotal = await units.CountAsync(ct);
        var unitActive = await units.CountAsync(item => item.Status == RegistryStatus.Active, ct);
        var institutionTotal = await institutions.CountAsync(ct);
        var institutionActive = await institutions.CountAsync(item => item.Status == RegistryStatus.Active, ct);
        var changeTotal = await audit.CountAsync(ct);
        var changesByType = await audit.GroupBy(item => item.RecordType)
            .Select(group => new { recordType = group.Key, count = group.Count() })
            .OrderBy(item => item.recordType).ToListAsync(ct);
        var changesByDay = await audit.GroupBy(item => item.OccurredAt.Date)
            .Select(group => new { date = group.Key, count = group.Count() })
            .OrderBy(item => item.date).ToListAsync(ct);

        telemetry.Record("national_registry", "success", Stopwatch.GetElapsedTime(started));
        return Results.Ok(new
        {
            generatedAt = DateTimeOffset.UtcNow,
            period,
            registry = new
            {
                ministries = new { total = ministryTotal, active = ministryActive },
                administrativeUnits = new { total = unitTotal, active = unitActive },
                educationalInstitutions = new { total = institutionTotal, active = institutionActive }
            },
            changes = new { total = changeTotal, byRecordType = changesByType, byDay = changesByDay }
        });
    }

    private static async Task<IResult> GetInstitutionWorkforceReportAsync(
        Guid institutionId, DateOnly? from, DateOnly? to, NegDbContext database,
        ReportingTelemetry telemetry, CancellationToken ct)
    {
        if (institutionId == Guid.Empty) return Results.NotFound();
        if (!TryResolvePeriod(from, to, out var period))
        {
            telemetry.Record("institution_workforce", "invalid_period", TimeSpan.Zero);
            return Results.BadRequest(new { error = "invalid_reporting_period", maximumDays = MaximumPeriodDays });
        }

        // InstitutionTenantContextMiddleware has already verified an active membership,
        // opened a transaction and set transaction-local neg.tenant_id. FORCE RLS remains active.
        using var activity = ReportingTelemetry.ActivitySource.StartActivity("report.institution_workforce", ActivityKind.Internal);
        activity?.SetTag("neg.report.type", "institution_workforce");
        var started = Stopwatch.GetTimestamp();
        var memberships = database.InstitutionMemberships.AsNoTracking()
            .Where(item => item.InstitutionId == institutionId);
        var now = DateTimeOffset.UtcNow;
        var total = await memberships.CountAsync(ct);
        var active = await memberships.CountAsync(item => item.Status == InstitutionMembershipStatus.Active
            && item.ValidFrom <= now && (item.ExpiresAt == null || item.ExpiresAt > now), ct);
        var pending = await memberships.CountAsync(item => item.Status == InstitutionMembershipStatus.Pending, ct);
        var suspended = await memberships.CountAsync(item => item.Status == InstitutionMembershipStatus.Suspended, ct);
        var revoked = await memberships.CountAsync(item => item.Status == InstitutionMembershipStatus.Revoked, ct);

        var startUtc = ToUtcStart(period.From);
        var endUtc = ToUtcStart(period.To.AddDays(1));
        var onboarding = await memberships.Where(item => item.CreatedAt >= startUtc && item.CreatedAt < endUtc)
            .GroupBy(item => item.CreatedAt.Date)
            .Select(group => new { date = group.Key, count = group.Count() })
            .OrderBy(item => item.date).ToListAsync(ct);
        telemetry.Record("institution_workforce", "success", Stopwatch.GetElapsedTime(started));
        return Results.Ok(new
        {
            generatedAt = DateTimeOffset.UtcNow,
            period,
            workforce = new
            {
                totalMemberships = total,
                activeMemberships = active,
                pendingMemberships = pending,
                suspendedMemberships = suspended,
                revokedMemberships = revoked
            },
            onboarding = new
            {
                daily = onboarding.Where(item => item.count >= MinimumPublishedCohort),
                suppressedDays = onboarding.Count(item => item.count < MinimumPublishedCohort)
            }
        });
    }

    private static bool TryResolvePeriod(DateOnly? from, DateOnly? to, out ReportPeriod period)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? end.AddDays(-29);
        if (start > end || end == DateOnly.MaxValue || end.DayNumber - start.DayNumber + 1 > MaximumPeriodDays)
        {
            period = default;
            return false;
        }
        period = new ReportPeriod(start, end);
        return true;
    }

    private static DateTime ToUtcStart(DateOnly date) =>
        new(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Utc);

    private readonly record struct ReportPeriod(DateOnly From, DateOnly To);
}
