using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Read-only audit history for a national ministry authority record.</summary>
public static class NationalMinistryAuditEndpoints
{
    public static IEndpointRouteBuilder MapNationalMinistryAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/ministries")
            .WithTags("National Ministry Management")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/{ministryId:guid}/audit", async (
            Guid ministryId,
            int? limit,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var pageSize = limit ?? 50;
            if (pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_audit_limit" });

            var exists = await database.MinistryAuthorities.AsNoTracking()
                .AnyAsync(item => item.Id == ministryId, cancellationToken);
            if (!exists) return Results.NotFound();

            var recordId = ministryId.ToString("D");
            var events = await database.RegistryAuditEvents.AsNoTracking()
                .Where(item => item.RecordType == "MinistryAuthority" && item.RecordId == recordId)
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

            return Results.Ok(new { ministryId, count = events.Count, items = events });
        })
        .WithName("GetNationalMinistryAuditHistory")
        .WithSummary("Returns bounded audit history for a national ministry authority record.");

        return endpoints;
    }
}
