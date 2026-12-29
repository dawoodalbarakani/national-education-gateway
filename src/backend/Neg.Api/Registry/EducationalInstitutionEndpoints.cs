using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static partial class EducationalInstitutionEndpoints
{
    private static readonly Regex KeyPattern = KeyRegex();
    private static readonly Regex CodePattern = CodeRegex();

    public static IEndpointRouteBuilder MapEducationalInstitutionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry/institutions")
            .WithTags("Educational Institution Registry")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/types", async (NegDbContext db, CancellationToken ct) =>
            Results.Ok(await db.EducationalInstitutionTypes.AsNoTracking()
                .OrderBy(type => type.Key).ToListAsync(ct)))
            .WithName("ListEducationalInstitutionTypes");

        group.MapPost("/types", async (
            EducationalInstitutionTypeRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            if (ActorId(principal) is null) return Results.Unauthorized();
            var key = request.Key?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            if (key is null || !KeyPattern.IsMatch(key)
                || string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.BadRequest(new { error = "invalid_institution_type" });
            if (await db.EducationalInstitutionTypes.AnyAsync(type => type.Key == key, ct))
                return Results.Conflict(new { error = "institution_type_key_exists" });

            var type = new EducationalInstitutionType
            {
                Id = Guid.NewGuid(), Key = key, Name = name, CreatedAt = DateTimeOffset.UtcNow
            };
            db.EducationalInstitutionTypes.Add(type);
            db.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(), RecordType = "EducationalInstitutionType",
                RecordId = type.Id.ToString("D"), Action = "created", ActorUserId = ActorId(principal)!.Value,
                NewStatus = RegistryStatus.Active, ReasonCode = "educational_institution_type_created",
                CorrelationId = http.TraceIdentifier[..Math.Min(64, http.TraceIdentifier.Length)],
                OccurredAt = type.CreatedAt
            });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "institution_type_key_exists" }); }
            return Results.Created($"/api/v1/registry/institutions/types/{type.Id}", type);
        }).WithName("CreateEducationalInstitutionType");

        group.MapGet("/", async (
            Guid? institutionTypeId,
            Guid? ministryAuthorityId,
            Guid? administrativeUnitId,
            RegistryStatus? status,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var query = db.EducationalInstitutions.AsNoTracking();
            if (institutionTypeId is not null) query = query.Where(item => item.InstitutionTypeId == institutionTypeId);
            if (ministryAuthorityId is not null) query = query.Where(item => item.MinistryAuthorityId == ministryAuthorityId);
            if (administrativeUnitId is not null) query = query.Where(item => item.AdministrativeUnitId == administrativeUnitId);
            if (status is not null) query = query.Where(item => item.Status == status);
            return Results.Ok(await query.OrderBy(item => item.Code).Take(500).ToListAsync(ct));
        }).WithName("ListEducationalInstitutions");

        group.MapPost("/", async (
            EducationalInstitutionRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            var code = request.Code?.Trim().ToUpperInvariant();
            var officialName = request.OfficialName?.Trim();
            var displayName = request.DisplayName?.Trim();
            var ownerName = request.OwnerName?.Trim();
            var validFrom = request.ValidFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (code is null || !CodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(officialName) || officialName.Length > 200
                || string.IsNullOrWhiteSpace(displayName) || displayName.Length > 160
                || string.IsNullOrWhiteSpace(ownerName) || ownerName.Length > 160
                || !Enum.IsDefined(request.OwnershipType)
                || request.ValidTo is not null && request.ValidTo < validFrom)
                return Results.BadRequest(new { error = "invalid_educational_institution" });

            if (!await db.EducationalInstitutionTypes.AnyAsync(type => type.Id == request.InstitutionTypeId, ct))
                return Results.BadRequest(new { error = "institution_type_not_found" });
            var ministry = await db.MinistryAuthorities.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == request.MinistryAuthorityId, ct);
            if (ministry is null) return Results.BadRequest(new { error = "ministry_authority_not_found" });
            if (!IsCurrent(ministry.Status, ministry.ValidFrom, ministry.ValidTo))
                return Results.Conflict(new { error = "ministry_authority_not_active_or_effective" });
            if (request.AdministrativeUnitId is not null)
            {
                var unit = await db.AdministrativeUnits.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.Id == request.AdministrativeUnitId, ct);
                if (unit is null) return Results.BadRequest(new { error = "administrative_unit_not_found" });
                if (!IsCurrent(unit.Status, unit.ValidFrom, unit.ValidTo))
                    return Results.Conflict(new { error = "administrative_unit_not_active_or_effective" });
            }
            if (await db.EducationalInstitutions.AnyAsync(item => item.Code == code, ct))
                return Results.Conflict(new { error = "institution_code_exists" });

            var now = DateTimeOffset.UtcNow;
            var institution = new EducationalInstitution
            {
                Id = Guid.NewGuid(), Code = code, OfficialName = officialName, DisplayName = displayName,
                InstitutionTypeId = request.InstitutionTypeId, MinistryAuthorityId = request.MinistryAuthorityId,
                AdministrativeUnitId = request.AdministrativeUnitId, OwnershipType = request.OwnershipType,
                OwnerName = ownerName, Status = RegistryStatus.Active, ValidFrom = validFrom,
                ValidTo = request.ValidTo, CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid()
            };
            db.EducationalInstitutions.Add(institution);
            AddAudit(db, institution, actor.Value, "created", "educational_institution_created", null, RegistryStatus.Active,
                null, http.TraceIdentifier, now);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "institution_registry_conflict" }); }
            return Results.Created($"/api/v1/registry/institutions/{institution.Id}", institution);
        }).WithName("CreateEducationalInstitution");

        group.MapGet("/{institutionId:guid}", async (
            Guid institutionId, NegDbContext db, CancellationToken ct) =>
        {
            var institution = await db.EducationalInstitutions.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == institutionId, ct);
            return institution is null ? Results.NotFound() : Results.Ok(institution);
        }).WithName("GetEducationalInstitution");

        group.MapPut("/{institutionId:guid}", async (
            Guid institutionId,
            EducationalInstitutionUpdateRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
                return Results.BadRequest(new { error = "institution_update_reason_required" });
            var institution = await db.EducationalInstitutions
                .SingleOrDefaultAsync(item => item.Id == institutionId, ct);
            if (institution is null) return Results.NotFound();
            if (institution.Status == RegistryStatus.Archived)
                return Results.Conflict(new { error = "archived_institution_is_immutable" });

            var officialName = request.OfficialName?.Trim();
            var displayName = request.DisplayName?.Trim();
            var ownerName = request.OwnerName?.Trim();
            if (string.IsNullOrWhiteSpace(officialName) || officialName.Length > 200
                || string.IsNullOrWhiteSpace(displayName) || displayName.Length > 160
                || string.IsNullOrWhiteSpace(ownerName) || ownerName.Length > 160
                || !Enum.IsDefined(request.OwnershipType))
                return Results.BadRequest(new { error = "invalid_educational_institution" });

            if (!await db.EducationalInstitutionTypes.AnyAsync(type => type.Id == request.InstitutionTypeId, ct))
                return Results.BadRequest(new { error = "institution_type_not_found" });
            var ministry = await db.MinistryAuthorities.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == request.MinistryAuthorityId, ct);
            if (ministry is null) return Results.BadRequest(new { error = "ministry_authority_not_found" });
            if (ministry.Status != RegistryStatus.Active)
                return Results.Conflict(new { error = "ministry_authority_not_active" });
            if (request.AdministrativeUnitId is not null)
            {
                var unit = await db.AdministrativeUnits.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.Id == request.AdministrativeUnitId, ct);
                if (unit is null) return Results.BadRequest(new { error = "administrative_unit_not_found" });
                if (unit.Status != RegistryStatus.Active)
                    return Results.Conflict(new { error = "administrative_unit_not_active" });
            }

            institution.OfficialName = officialName;
            institution.DisplayName = displayName;
            institution.InstitutionTypeId = request.InstitutionTypeId;
            institution.MinistryAuthorityId = request.MinistryAuthorityId;
            institution.AdministrativeUnitId = request.AdministrativeUnitId;
            institution.OwnershipType = request.OwnershipType;
            institution.OwnerName = ownerName;
            institution.UpdatedAt = DateTimeOffset.UtcNow;
            institution.Version = Guid.NewGuid();
            AddAudit(db, institution, actor.Value, "updated", "educational_institution_updated",
                institution.Status, institution.Status, request.Reason.Trim(), http.TraceIdentifier, institution.UpdatedAt);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "institution_record_changed" }); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "institution_registry_conflict" }); }
            return Results.Ok(institution);
        }).WithName("UpdateEducationalInstitution");

        group.MapPost("/{institutionId:guid}/{action}", async (
            Guid institutionId,
            string action,
            EducationalInstitutionTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            NegDbContext db,
            CancellationToken ct) =>
        {
            var actor = ActorId(principal);
            if (actor is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
                return Results.BadRequest(new { error = "institution_transition_reason_required" });
            var institution = await db.EducationalInstitutions
                .SingleOrDefaultAsync(item => item.Id == institutionId, ct);
            if (institution is null) return Results.NotFound();

            var transition = (institution.Status, action.ToLowerInvariant()) switch
            {
                (RegistryStatus.Active, "suspend") => (RegistryStatus.Suspended, "suspended", "educational_institution_suspended"),
                (RegistryStatus.Suspended, "activate") => (RegistryStatus.Active, "activated", "educational_institution_activated"),
                (RegistryStatus.Active or RegistryStatus.Suspended, "retire") => (RegistryStatus.Archived, "retired", "educational_institution_retired"),
                _ => ((RegistryStatus, string, string)?)null
            };
            if (transition is null) return Results.Conflict(new { error = "invalid_institution_state_transition" });

            var previous = institution.Status;
            institution.Status = transition.Value.Item1;
            institution.UpdatedAt = DateTimeOffset.UtcNow;
            institution.Version = Guid.NewGuid();
            AddAudit(db, institution, actor.Value, transition.Value.Item2, transition.Value.Item3,
                previous, institution.Status, request.Reason.Trim(), http.TraceIdentifier, institution.UpdatedAt);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "institution_record_changed" }); }
            return Results.Ok(institution);
        }).WithName("TransitionEducationalInstitution");

        return endpoints;
    }

    private static void AddAudit(
        NegDbContext db,
        EducationalInstitution institution,
        Guid actorId,
        string action,
        string reasonCode,
        RegistryStatus? previous,
        RegistryStatus? current,
        string? reason,
        string? correlationId,
        DateTimeOffset occurredAt)
    {
        db.RegistryAuditEvents.Add(new RegistryAuditEvent
        {
            Id = Guid.NewGuid(),
            RecordType = "EducationalInstitution",
            RecordId = institution.Id.ToString("D"),
            Action = action,
            ActorUserId = actorId,
            PreviousStatus = previous,
            NewStatus = current,
            ReasonCode = reasonCode,
            Reason = reason,
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : correlationId[..Math.Min(64, correlationId.Length)],
            OccurredAt = occurredAt
        });
    }

    private static bool IsCurrent(RegistryStatus status, DateOnly validFrom, DateOnly? validTo)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return status == RegistryStatus.Active && validFrom <= today && (validTo is null || validTo >= today);
    }

    private static Guid? ActorId(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
        && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{2,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();
}
