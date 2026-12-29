using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Cross-record, read-only audit exploration for national registry governance.</summary>
public static class NationalRegistryAuditExplorerEndpoints
{
    private static readonly string[] AllowedRecordTypes =
    [
        "EducationalInstitution",
        "MinistryAuthority",
        "AdministrativeUnit",
        "CountryDeploymentProfile"
    ];

    public static IEndpointRouteBuilder MapNationalRegistryAuditExplorerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/admin/audit/registry", async (
            string? recordType,
            string? action,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int? limit,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var pageSize = limit ?? 50;
            if (pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_audit_limit" });
            if (from.HasValue && to.HasValue && from.Value > to.Value)
                return Results.BadRequest(new { error = "invalid_audit_date_range" });

            if (!string.IsNullOrWhiteSpace(recordType) &&
                !AllowedRecordTypes.Contains(recordType, StringComparer.Ordinal))
                return Results.BadRequest(new { error = "unsupported_registry_record_type" });

            var query = database.RegistryAuditEvents.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(recordType))
                query = query.Where(item => item.RecordType == recordType);
            if (!string.IsNullOrWhiteSpace(action))
            {
                var normalizedAction = action.Trim();
                if (normalizedAction.Length > 64)
                    return Results.BadRequest(new { error = "invalid_audit_action" });
                query = query.Where(item => item.Action == normalizedAction);
            }
            if (from.HasValue)
                query = query.Where(item => item.OccurredAt >= from.Value);
            if (to.HasValue)
                query = query.Where(item => item.OccurredAt <= to.Value);

            var events = await query
                .OrderByDescending(item => item.OccurredAt)
                .ThenByDescending(item => item.Id)
                .Take(pageSize)
                .Select(item => new
                {
                    item.Id,
                    item.RecordType,
                    item.RecordId,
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

            return Results.Ok(new { count = events.Count, limit = pageSize, items = events });
        })
        .RequireAuthorization(policy =>
            policy.RequireRole("PlatformAdministrator", "CountryAdministrator"))
        .WithTags("National Registry Audit")
        .WithName("SearchNationalRegistryAudit")
        .WithSummary("Searches a bounded, read-only timeline of national registry audit events.");

        return endpoints;
    }
}
