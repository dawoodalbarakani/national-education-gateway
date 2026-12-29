using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Read-only, role-protected audit history for a national institution record.</summary>
public static class NationalInstitutionAuditEndpoints
{
    public static IEndpointRouteBuilder MapNationalInstitutionAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/institutions")
            .WithTags("National Institution Management")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/{institutionId:guid}/audit", async (
            Guid institutionId,
            int? limit,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var pageSize = limit ?? 50;
            if (pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_audit_limit" });

            var exists = await database.EducationalInstitutions.AsNoTracking()
                .AnyAsync(item => item.Id == institutionId, cancellationToken);
            if (!exists) return Results.NotFound();

            var recordId = institutionId.ToString("D");
            var events = await database.RegistryAuditEvents.AsNoTracking()
                .Where(item => item.RecordType == "EducationalInstitution" && item.RecordId == recordId)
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
                    item.RelatedRecordId,
                    item.ReasonCode,
                    item.Reason,
                    item.CorrelationId,
                    item.OccurredAt
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new { institutionId, count = events.Count, items = events });
        })
        .WithName("GetNationalInstitutionAuditHistory")
        .WithSummary("Returns bounded audit history for a national institution registry record.");

        return endpoints;
    }
}
