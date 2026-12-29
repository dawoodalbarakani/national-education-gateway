using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class NationalDashboardEndpoints
{
    public static IEndpointRouteBuilder MapNationalDashboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/dashboard")
            .WithTags("National Administration Dashboard")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/summary", async (NegDbContext database, CancellationToken cancellationToken) =>
        {
            var recentChangesSince = DateTimeOffset.UtcNow.AddDays(-7);

            // These are national registry aggregates only. Tenant-owned operational,
            // learner, staff, and import payload data is deliberately excluded.
            var countryConfigured = await database.CountryDeploymentProfiles
                .AsNoTracking()
                .AnyAsync(cancellationToken);

            var ministryTotal = await database.MinistryAuthorities
                .AsNoTracking()
                .CountAsync(cancellationToken);
            var ministryActive = await database.MinistryAuthorities
                .AsNoTracking()
                .CountAsync(item => item.Status == RegistryStatus.Active, cancellationToken);

            var administrativeUnitTotal = await database.AdministrativeUnits
                .AsNoTracking()
                .CountAsync(cancellationToken);
            var administrativeUnitActive = await database.AdministrativeUnits
                .AsNoTracking()
                .CountAsync(item => item.Status == RegistryStatus.Active, cancellationToken);

            var institutionTotal = await database.EducationalInstitutions
                .AsNoTracking()
                .CountAsync(cancellationToken);
            var institutionActive = await database.EducationalInstitutions
                .AsNoTracking()
                .CountAsync(item => item.Status == RegistryStatus.Active, cancellationToken);

            var recentRegistryChanges = await database.RegistryAuditEvents
                .AsNoTracking()
                .CountAsync(item => item.OccurredAt >= recentChangesSince, cancellationToken);

            return Results.Ok(new
            {
                generatedAt = DateTimeOffset.UtcNow,
                countryProfileConfigured = countryConfigured,
                ministries = new { total = ministryTotal, active = ministryActive },
                administrativeUnits = new { total = administrativeUnitTotal, active = administrativeUnitActive },
                educationalInstitutions = new { total = institutionTotal, active = institutionActive },
                recentRegistryChanges
            });
        })
        .WithName("GetNationalAdministrationDashboardSummary")
        .WithSummary("Returns aggregate national registry indicators without exposing tenant-owned operational data.");

        return endpoints;
    }
}
