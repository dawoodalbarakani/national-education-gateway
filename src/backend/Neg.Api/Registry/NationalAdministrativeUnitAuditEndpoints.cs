using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Read-only, role-protected audit history for administrative hierarchy units.</summary>
public static class NationalAdministrativeUnitAuditEndpoints
{
    public static IEndpointRouteBuilder MapNationalAdministrativeUnitAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/administrative/units")
            .WithTags("National Administrative Hierarchy")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/{unitId:guid}/audit", async (
            Guid unitId,
            int? limit,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var pageSize = limit ?? 50;
            if (pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_audit_limit" });

            var exists = await database.AdministrativeUnits.AsNoTracking()
                .AnyAsync(item => item.Id == unitId, cancellationToken);
            if (!exists) return Results.NotFound();

            var recordId = unitId.ToString("D");
            var events = await database.RegistryAuditEvents.AsNoTracking()
                .Where(item => item.RecordType == "AdministrativeUnit" && item.RecordId == recordId)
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
                    item.PreviousParentId,
                    item.NewParentId,
                    item.ReasonCode,
                    item.Reason,
                    item.CorrelationId,
                    item.OccurredAt
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new { unitId, count = events.Count, items = events });
        })
        .WithName("GetNationalAdministrativeUnitAuditHistory")
        .WithSummary("Returns bounded, read-only audit history for an administrative hierarchy unit.");

        return endpoints;
    }
}
