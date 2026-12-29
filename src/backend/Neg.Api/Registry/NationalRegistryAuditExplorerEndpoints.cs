using System.Globalization;
using System.Text;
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
            string? cursor,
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
            if (!string.IsNullOrWhiteSpace(action) && action.Trim().Length > 64)
                return Results.BadRequest(new { error = "invalid_audit_action" });

            DateTimeOffset cursorAt = default;
            Guid cursorId = default;
            if (!string.IsNullOrWhiteSpace(cursor) && !TryDecodeCursor(cursor, out cursorAt, out cursorId))
                return Results.BadRequest(new { error = "invalid_audit_cursor" });

            var query = database.RegistryAuditEvents.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(recordType))
                query = query.Where(item => item.RecordType == recordType);
            if (!string.IsNullOrWhiteSpace(action))
            {
                var normalizedAction = action.Trim();
                query = query.Where(item => item.Action == normalizedAction);
            }
            if (from.HasValue)
                query = query.Where(item => item.OccurredAt >= from.Value);
            if (to.HasValue)
                query = query.Where(item => item.OccurredAt <= to.Value);
            if (!string.IsNullOrWhiteSpace(cursor))
                query = query.Where(item => item.OccurredAt < cursorAt ||
                    (item.OccurredAt == cursorAt && item.Id.CompareTo(cursorId) < 0));

            var rows = await query
                .OrderByDescending(item => item.OccurredAt)
                .ThenByDescending(item => item.Id)
                .Take(pageSize + 1)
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

            var hasMore = rows.Count > pageSize;
            var items = rows.Take(pageSize).ToArray();
            var nextCursor = hasMore && items.Length > 0
                ? EncodeCursor(items[^1].OccurredAt, items[^1].Id)
                : null;

            return Results.Ok(new { count = items.Length, limit = pageSize, hasMore, nextCursor, items });
        })
        .RequireAuthorization(policy =>
            policy.RequireRole("PlatformAdministrator", "CountryAdministrator"))
        .WithTags("National Registry Audit")
        .WithName("SearchNationalRegistryAudit")
        .WithSummary("Searches a bounded, read-only timeline of national registry audit events using cursor pagination.");

        return endpoints;
    }

    private static string EncodeCursor(DateTimeOffset occurredAt, Guid id)
    {
        var value = occurredAt.ToString("O", CultureInfo.InvariantCulture) + "|" + id.ToString("D");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static bool TryDecodeCursor(string value, out DateTimeOffset occurredAt, out Guid id)
    {
        occurredAt = default;
        id = default;
        try
        {
            var normalized = value.Replace('-', '+').Replace('_', '/');
            normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
            var separator = decoded.LastIndexOf('|');
            return separator > 0 &&
                DateTimeOffset.TryParse(decoded[..separator], CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out occurredAt) &&
                Guid.TryParseExact(decoded[(separator + 1)..], "D", out id);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
