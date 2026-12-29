using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static partial class AdministrativeHierarchyEndpoints
{
    private static readonly Regex KeyPattern = KeyRegex();
    private static readonly Regex CodePattern = CodeRegex();

    public static IEndpointRouteBuilder MapAdministrativeHierarchyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry/administrative")
            .WithTags("Administrative Hierarchy")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/types", async (NegDbContext db, CancellationToken ct) =>
            Results.Ok(await db.AdministrativeUnitTypes.AsNoTracking()
                .OrderBy(type => type.LevelOrder).ToListAsync(ct)))
            .WithName("ListAdministrativeUnitTypes");

        group.MapPost("/types", async (
            AdministrativeUnitTypeRequest request,
            ClaimsPrincipal principal,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            var key = request.Key?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            if (key is null || !KeyPattern.IsMatch(key)
                || string.IsNullOrWhiteSpace(name) || name.Length > 120
                || request.LevelOrder is < 1 or > 16)
                return Results.BadRequest(new { error = "invalid_administrative_unit_type" });

            if (await db.AdministrativeUnitTypes.AnyAsync(type =>
                type.Key == key || type.LevelOrder == request.LevelOrder, ct))
                return Results.Conflict(new { error = "administrative_unit_type_key_or_level_exists" });

            if (request.ParentTypeId is null && request.LevelOrder != 1)
                return Results.BadRequest(new { error = "root_type_must_be_level_one" });

            if (request.ParentTypeId is not null)
            {
                var parentType = await db.AdministrativeUnitTypes
                    .SingleOrDefaultAsync(type => type.Id == request.ParentTypeId, ct);
                if (parentType is null) return Results.BadRequest(new { error = "parent_type_not_found" });
                if (parentType.LevelOrder + 1 != request.LevelOrder)
                    return Results.BadRequest(new { error = "parent_type_must_be_previous_level" });
            }

            var type = new AdministrativeUnitType
            {
                Id = Guid.NewGuid(), Key = key, Name = name,
                LevelOrder = request.LevelOrder, ParentTypeId = request.ParentTypeId,
                CreatedAt = DateTimeOffset.UtcNow
            };
            db.AdministrativeUnitTypes.Add(type);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "administrative_unit_type_conflict" }); }
            return Results.Created($"/api/v1/registry/administrative/types/{type.Id}", type);
        }).WithName("CreateAdministrativeUnitType");

        group.MapGet("/units", async (
            Guid? typeId, Guid? parentId, RegistryStatus? status,
            NegDbContext db, CancellationToken ct) =>
        {
            var query = db.AdministrativeUnits.AsNoTracking();
            if (typeId is not null) query = query.Where(unit => unit.TypeId == typeId);
            if (parentId is not null) query = query.Where(unit => unit.ParentId == parentId);
            if (status is not null) query = query.Where(unit => unit.Status == status);
            return Results.Ok(await query.OrderBy(unit => unit.Code).ToListAsync(ct));
        }).WithName("ListAdministrativeUnits");

        group.MapPost("/units", async (
            AdministrativeUnitRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            var validFrom = request.ValidFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (code is null || !CodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(name) || name.Length > 160
                || request.ValidTo is not null && request.ValidTo < validFrom)
                return Results.BadRequest(new { error = "invalid_administrative_unit" });

            var type = await db.AdministrativeUnitTypes
                .SingleOrDefaultAsync(item => item.Id == request.TypeId, ct);
            if (type is null) return Results.BadRequest(new { error = "administrative_unit_type_not_found" });

            if (type.ParentTypeId is null)
            {
                if (request.ParentId is not null)
                    return Results.BadRequest(new { error = "root_unit_cannot_have_parent" });
            }
            else
            {
                if (request.ParentId is null)
                    return Results.BadRequest(new { error = "parent_unit_required" });
                var parent = await db.AdministrativeUnits
                    .SingleOrDefaultAsync(item => item.Id == request.ParentId, ct);
                if (parent is null || parent.TypeId != type.ParentTypeId)
                    return Results.BadRequest(new { error = "parent_unit_type_mismatch" });
                if (parent.Status != RegistryStatus.Active)
                    return Results.Conflict(new { error = "parent_unit_not_active" });
            }

            if (await db.AdministrativeUnits.AnyAsync(unit =>
                unit.TypeId == request.TypeId && unit.Code == code, ct))
                return Results.Conflict(new { error = "administrative_unit_code_exists" });

            var now = DateTimeOffset.UtcNow;
            var unit = new AdministrativeUnit
            {
                Id = Guid.NewGuid(), TypeId = type.Id,
                ParentId = request.ParentId, ParentTypeId = type.ParentTypeId,
                Code = code, Name = name, Status = RegistryStatus.Active,
                ValidFrom = validFrom, ValidTo = request.ValidTo,
                CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid()
            };
            db.AdministrativeUnits.Add(unit);
            db.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(), RecordType = "AdministrativeUnit",
                RecordId = unit.Id.ToString("D"), Action = "created",
                ActorUserId = actor.Value, NewStatus = RegistryStatus.Active,
                ReasonCode = "administrative_unit_created",
                CorrelationId = Limit(http.TraceIdentifier, 64), OccurredAt = now
            });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "administrative_unit_conflict" }); }
            return Results.Created($"/api/v1/registry/administrative/units/{unit.Id}", unit);
        }).WithName("CreateAdministrativeUnit");

        group.MapGet("/units/{unitId:guid}", async (
            Guid unitId, NegDbContext db, CancellationToken ct) =>
        {
            var unit = await db.AdministrativeUnits.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == unitId, ct);
            return unit is null ? Results.NotFound() : Results.Ok(unit);
        }).WithName("GetAdministrativeUnit");

        group.MapPost("/units/{unitId:guid}/move", async (
            Guid unitId,
            AdministrativeUnitMoveRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
                return Results.BadRequest(new { error = "move_reason_required" });
            var unit = await db.AdministrativeUnits.SingleOrDefaultAsync(item => item.Id == unitId, ct);
            if (unit is null) return Results.NotFound();
            var type = await db.AdministrativeUnitTypes.SingleAsync(item => item.Id == unit.TypeId, ct);

            if (type.ParentTypeId is null && request.ParentId is not null)
                return Results.BadRequest(new { error = "root_unit_cannot_have_parent" });
            if (type.ParentTypeId is not null)
            {
                if (request.ParentId is null)
                    return Results.BadRequest(new { error = "parent_unit_required" });
                var parent = await db.AdministrativeUnits.SingleOrDefaultAsync(item => item.Id == request.ParentId, ct);
                if (parent is null || parent.TypeId != type.ParentTypeId || parent.Status != RegistryStatus.Active)
                    return Results.BadRequest(new { error = "parent_unit_type_mismatch_or_inactive" });
                if (parent.Id == unit.Id || await IsDescendantAsync(db, unit.Id, parent.Id, ct))
                    return Results.Conflict(new { error = "administrative_hierarchy_cycle" });
            }

            var previousParent = unit.ParentId;
            if (previousParent == request.ParentId) return Results.Conflict(new { error = "parent_unchanged" });
            unit.ParentId = request.ParentId;
            unit.ParentTypeId = type.ParentTypeId;
            unit.UpdatedAt = DateTimeOffset.UtcNow;
            unit.Version = Guid.NewGuid();
            db.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(), RecordType = "AdministrativeUnit",
                RecordId = unit.Id.ToString("D"), Action = "moved",
                ActorUserId = actor.Value, PreviousParentId = previousParent, NewParentId = request.ParentId,
                PreviousStatus = unit.Status, NewStatus = unit.Status,
                ReasonCode = "administrative_unit_moved",
                Reason = request.Reason.Trim(),
                CorrelationId = Limit(http.TraceIdentifier, 64),
                OccurredAt = unit.UpdatedAt
            });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "administrative_unit_changed" }); }
            return Results.Ok(unit);
        }).WithName("MoveAdministrativeUnit");

        group.MapGet("/tree", async (NegDbContext db, CancellationToken ct) =>
        {
            var types = await db.AdministrativeUnitTypes.AsNoTracking()
                .OrderBy(type => type.LevelOrder).ToListAsync(ct);
            var units = await db.AdministrativeUnits.AsNoTracking()
                .OrderBy(unit => unit.Code).ToListAsync(ct);
            return Results.Ok(new { types, units });
        }).WithName("GetAdministrativeHierarchy");

        return endpoints;
    }

    private static async Task<bool> IsDescendantAsync(
        NegDbContext db, Guid ancestorId, Guid candidateId, CancellationToken ct)
    {
        var visited = new HashSet<Guid>();
        var currentId = (Guid?)candidateId;
        while (currentId is not null)
        {
            if (!visited.Add(currentId.Value)) return true;
            if (currentId.Value == ancestorId) return true;
            currentId = await db.AdministrativeUnits
                .Where(unit => unit.Id == currentId.Value)
                .Select(unit => unit.ParentId)
                .SingleOrDefaultAsync(ct);
        }
        return false;
    }

    private static Guid? ActorId(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
        && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static string? Limit(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, length)];

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();
}
