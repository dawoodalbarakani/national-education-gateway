using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Read-only audit history for the singleton country deployment profile.</summary>
public static class NationalCountryProfileAuditEndpoints
{
    public static IEndpointRouteBuilder MapNationalCountryProfileAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/country")
            .WithTags("National Country Management")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/audit", async (
            int? limit,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var pageSize = limit ?? 50;
            if (pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_audit_limit" });

            var exists = await database.CountryDeploymentProfiles.AsNoTracking()
                .AnyAsync(item => item.Id == 1, cancellationToken);
            if (!exists) return Results.NotFound();

            var events = await database.RegistryAuditEvents.AsNoTracking()
                .Where(item => item.RecordType == "CountryDeploymentProfile" && item.RecordId == "1")
                .OrderByDescending(item => item.OccurredAt)
                .ThenByDescending(item => item.Id)
                .Take(pageSize)
                .Select(item => new
                {
                    item.Id,
                    item.Action,
                    item.ActorUserId,
                    item.PreviousStatus,
                    item.NewStatus,
                    item.RelatedRecordId,
                    item.ReasonCode,
                    item.Reason,
                    item.CorrelationId,
                    item.OccurredAt
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new { countryProfileId = 1, count = events.Count, items = events });
        })
        .WithName("GetNationalCountryProfileAuditHistory")
        .WithSummary("Returns bounded audit history for the national country deployment profile.");

        return endpoints;
    }
}
