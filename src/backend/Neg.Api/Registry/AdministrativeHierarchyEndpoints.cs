using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static partial class AdministrativeHierarchyEndpoints
{
    private static readonly Regex CodePattern = CodeRegex();

    public static IEndpointRouteBuilder MapAdministrativeHierarchyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry")
            .WithTags("Administrative Hierarchy")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/administrative-unit-types", async (
            bool? enabled,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var query = database.AdministrativeUnitTypes.AsNoTracking();
            if (enabled is not null) query = query.Where(type => type.IsEnabled == enabled);
            return Results.Ok(await query.OrderBy(type => type.Depth).ThenBy(type => type.Code)
                .ToListAsync(cancellationToken));
        }).WithName("ListAdministrativeUnitTypes");

        group.MapPost("/administrative-unit-types", async (
            AdministrativeUnitTypeRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();

            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            if (code is null || !CodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(name) || name.Length > 128)
                return Results.BadRequest(new { error = "invalid_administrative_unit_type" });

            var depth = 0;
            if (request.ParentTypeId is not null)
            {
                var parentType = await database.AdministrativeUnitTypes
                    .SingleOrDefaultAsync(type => type.Id == request.ParentTypeId, cancellationToken);
                if (parentType is null || !parentType.IsEnabled)
                    return Results.BadRequest(new { error = "parent_unit_type_not_found_or_disabled" });
                depth = parentType.Depth + 1;
            }

            if (await database.AdministrativeUnitTypes.AnyAsync(type => type.Code == code, cancellationToken))
                return Results.Conflict(new { error = "administrative_unit_type_code_exists" });

            var now = DateTimeOffset.UtcNow;
            var type = new AdministrativeUnitType
            {
                Id = Guid.NewGuid(),
                ParentTypeId = request.ParentTypeId,
                Code = code,
                Name = name,
                Depth = depth,
                IsEnabled = true,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            };
            database.AdministrativeUnitTypes.Add(type);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "AdministrativeUnitType",
                RecordId = type.Id.ToString("D"),
                Action = "created",
                ActorUserId = actorId.Value,
                ReasonCode = "administrative_unit_type_created",
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "administrative_unit_type_code_exists" }); }

            return Results.Created($"/api/v1/registry/administrative-unit-types/{type.Id}", type);
        }).WithName("CreateAdministrativeUnitType");

        group.MapGet("/administrative-units", async (
            Guid? typeId,
            Guid? parentId,
            RegistryStatus? status,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var query = database.AdministrativeUnits.AsNoTracking();
            if (typeId is not null) query = query.Where(unit => unit.TypeId == typeId);
            if (parentId is not null) query = query.Where(unit => unit.ParentId == parentId);
            if (status is not null) query = query.Where(unit => unit.Status == status);
            return Results.Ok(await query.OrderBy(unit => unit.Code).ToListAsync(cancellationToken));
        }).WithName("ListAdministrativeUnits");

        group.MapPost("/administrative-units", async (
            AdministrativeUnitRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();

            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            var validFrom = request.ValidFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (request.TypeId == Guid.Empty || code is null || !CodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(name) || name.Length > 160
                || request.ValidTo is not null && request.ValidTo < validFrom)
                return Results.BadRequest(new { error = "invalid_administrative_unit" });

            var type = await database.AdministrativeUnitTypes.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == request.TypeId && candidate.IsEnabled, cancellationToken);
            if (type is null) return Results.BadRequest(new { error = "administrative_unit_type_not_found_or_disabled" });

            AdministrativeUnit? parent = null;
            if (type.ParentTypeId is null && request.ParentId is not null)
                return Results.BadRequest(new { error = "root_unit_cannot_have_parent" });
            if (type.ParentTypeId is not null)
            {
                if (request.ParentId is null)
                    return Results.BadRequest(new { error = "parent_unit_required" });

                parent = await database.AdministrativeUnits.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.Id == request.ParentId, cancellationToken);
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (parent is null || parent.TypeId != type.ParentTypeId
                    || parent.Status != RegistryStatus.Active
                    || parent.ValidFrom > today
                    || parent.ValidTo is not null && parent.ValidTo < today)
                    return Results.BadRequest(new { error = "parent_unit_invalid_or_inactive" });
            }

            if (await database.AdministrativeUnits.AnyAsync(
                unit => unit.TypeId == type.Id && unit.Code == code, cancellationToken))
                return Results.Conflict(new { error = "administrative_unit_code_exists" });

            var now = DateTimeOffset.UtcNow;
            var unit = new AdministrativeUnit
            {
                Id = Guid.NewGuid(),
                TypeId = type.Id,
                ParentTypeId = type.ParentTypeId,
                ParentId = parent?.Id,
                Code = code,
                Name = name,
                Status = RegistryStatus.Active,
                ValidFrom = validFrom,
                ValidTo = request.ValidTo,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            };
            database.AdministrativeUnits.Add(unit);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "AdministrativeUnit",
                RecordId = unit.Id.ToString("D"),
                Action = "created",
                ActorUserId = actorId.Value,
                NewStatus = RegistryStatus.Active,
                ReasonCode = "administrative_unit_created",
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "administrative_unit_code_or_parent_conflict" }); }

            return Results.Created($"/api/v1/registry/administrative-units/{unit.Id}", unit);
        }).WithName("CreateAdministrativeUnit");

        group.MapGet("/administrative-units/{unitId:guid}", async (
            Guid unitId,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var unit = await database.AdministrativeUnits.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == unitId, cancellationToken);
            return unit is null ? Results.NotFound() : Results.Ok(unit);
        }).WithName("GetAdministrativeUnit");

        group.MapPost("/administrative-units/{unitId:guid}/{action}", async (
            Guid unitId,
            string action,
            RegistryTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();
            var unit = await database.AdministrativeUnits
                .SingleOrDefaultAsync(candidate => candidate.Id == unitId, cancellationToken);
            if (unit is null) return Results.NotFound();

            var transition = (unit.Status, action.ToLowerInvariant()) switch
            {
                (RegistryStatus.Active, "suspend") => (RegistryStatus.Suspended, "suspended", "administrative_unit_suspended"),
                (RegistryStatus.Suspended, "activate") => (RegistryStatus.Active, "activated", "administrative_unit_activated"),
                (RegistryStatus.Active or RegistryStatus.Suspended, "archive") => (RegistryStatus.Archived, "archived", "administrative_unit_archived"),
                _ => ((RegistryStatus, string, string)?)null
            };
            if (transition is null) return Results.Conflict(new { error = "invalid_administrative_unit_transition" });
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
                return Results.BadRequest(new { error = "transition_reason_required_or_invalid" });

            if (transition.Value.Item1 == RegistryStatus.Archived
                && await database.AdministrativeUnits.AnyAsync(
                    child => child.ParentId == unit.Id && child.Status == RegistryStatus.Active,
                    cancellationToken))
                return Results.Conflict(new { error = "active_child_units_prevent_archival" });

            var now = DateTimeOffset.UtcNow;
            var previous = unit.Status;
            unit.Status = transition.Value.Item1;
            unit.UpdatedAt = now;
            unit.Version = Guid.NewGuid();
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "AdministrativeUnit",
                RecordId = unit.Id.ToString("D"),
                Action = transition.Value.Item2,
                ActorUserId = actorId.Value,
                PreviousStatus = previous,
                NewStatus = unit.Status,
                ReasonCode = transition.Value.Item3,
                Reason = request.Reason.Trim(),
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "administrative_unit_changed" }); }

            return Results.Ok(unit);
        }).WithName("TransitionAdministrativeUnit");

        return endpoints;
    }

    private static Guid? GetActorId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            && principal.Identity?.IsAuthenticated == true ? actorId : null;

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();
}
