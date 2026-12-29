using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class OrganizationLifecycleEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationLifecycleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry")
            .WithTags("Organization Lifecycle")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapPost("/lifecycle/ministries/{organizationId:guid}", TransitionMinistryAsync)
            .WithName("TransitionMinistryLifecycle");
        group.MapPost("/lifecycle/institutions/{organizationId:guid}", TransitionInstitutionAsync)
            .WithName("TransitionInstitutionLifecycle");

        return endpoints;
    }

    private static async Task<IResult> TransitionMinistryAsync(
        Guid organizationId,
        OrganizationLifecycleRequest request,
        ClaimsPrincipal principal,
        HttpContext http,
        NegDbContext db,
        CancellationToken ct)
    {
        var actor = ActorId(principal);
        if (actor is null) return Results.Unauthorized();
        if (!ValidateRequest(request, out var action)) return Results.BadRequest(new { error = "invalid_lifecycle_request" });

        var entity = await db.MinistryAuthorities.SingleOrDefaultAsync(item => item.Id == organizationId, ct);
        if (entity is null) return Results.NotFound();
        var transition = await ResolveTransitionAsync(
            db, entity.Status, action, request.TargetId, entity.Id,
            target => db.MinistryAuthorities.AsNoTracking().AnyAsync(item =>
                item.Id == target && item.Status == RegistryStatus.Active
                && item.ValidFrom <= DateOnly.FromDateTime(DateTime.UtcNow)
                && (item.ValidTo == null || item.ValidTo >= DateOnly.FromDateTime(DateTime.UtcNow)), ct));
        if (!transition.Succeeded) return Results.Conflict(new { error = transition.Error });

        var now = DateTimeOffset.UtcNow;
        var previous = entity.Status;
        entity.Status = transition.Status;
        entity.MergedIntoId = transition.RelatedId;
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        db.RegistryAuditEvents.Add(CreateAudit(
            "MinistryAuthority", entity.Id, actor.Value, previous, entity.Status,
            transition.Action, request.Reason, transition.RelatedId, http.TraceIdentifier, now));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "organization_record_changed" }); }
        catch (DbUpdateException) { return Results.Conflict(new { error = "organization_lifecycle_conflict" }); }

        return Results.Ok(entity);
    }

    private static async Task<IResult> TransitionInstitutionAsync(
        Guid organizationId,
        OrganizationLifecycleRequest request,
        ClaimsPrincipal principal,
        HttpContext http,
        NegDbContext db,
        CancellationToken ct)
    {
        var actor = ActorId(principal);
        if (actor is null) return Results.Unauthorized();
        if (!ValidateRequest(request, out var action)) return Results.BadRequest(new { error = "invalid_lifecycle_request" });

        var entity = await db.EducationalInstitutions.SingleOrDefaultAsync(item => item.Id == organizationId, ct);
        if (entity is null) return Results.NotFound();
        var transition = await ResolveTransitionAsync(
            db, entity.Status, action, request.TargetId, entity.Id,
            target => db.EducationalInstitutions.AsNoTracking().AnyAsync(item =>
                item.Id == target && item.Status == RegistryStatus.Active
                && item.ValidFrom <= DateOnly.FromDateTime(DateTime.UtcNow)
                && (item.ValidTo == null || item.ValidTo >= DateOnly.FromDateTime(DateTime.UtcNow)), ct));
        if (!transition.Succeeded) return Results.Conflict(new { error = transition.Error });

        var now = DateTimeOffset.UtcNow;
        var previous = entity.Status;
        entity.Status = transition.Status;
        entity.MergedIntoId = transition.RelatedId;
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        db.RegistryAuditEvents.Add(CreateAudit(
            "EducationalInstitution", entity.Id, actor.Value, previous, entity.Status,
            transition.Action, request.Reason, transition.RelatedId, http.TraceIdentifier, now));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "organization_record_changed" }); }
        catch (DbUpdateException) { return Results.Conflict(new { error = "organization_lifecycle_conflict" }); }

        return Results.Ok(entity);
    }

    private static async Task<TransitionResult> ResolveTransitionAsync(
        NegDbContext db,
        RegistryStatus current,
        string action,
        Guid? targetId,
        Guid sourceId,
        Func<Guid, Task<bool>> targetIsActive)
    {
        if (action == "merge")
        {
            if (current is not (RegistryStatus.Active or RegistryStatus.Suspended))
                return TransitionResult.Fail("invalid_state_transition");
            if (targetId is null || targetId == sourceId)
                return TransitionResult.Fail("merge_target_required");
            if (!await targetIsActive(targetId.Value))
                return TransitionResult.Fail("merge_target_must_be_active");
            return TransitionResult.Success(RegistryStatus.Merged, "merged", targetId);
        }

        if (targetId is not null) return TransitionResult.Fail("target_only_allowed_for_merge");
        return (current, action) switch
        {
            (RegistryStatus.Draft, "submit") =>
                TransitionResult.Success(RegistryStatus.PendingApproval, "submitted"),
            (RegistryStatus.PendingApproval, "approve") =>
                TransitionResult.Success(RegistryStatus.Approved, "approved"),
            (RegistryStatus.Approved, "activate") or (RegistryStatus.Suspended, "activate") =>
                TransitionResult.Success(RegistryStatus.Active, "activated"),
            (RegistryStatus.Active, "suspend") =>
                TransitionResult.Success(RegistryStatus.Suspended, "suspended"),
            (RegistryStatus.Draft or RegistryStatus.PendingApproval or RegistryStatus.Approved
                or RegistryStatus.Active or RegistryStatus.Suspended, "close") =>
                TransitionResult.Success(RegistryStatus.Closed, "closed"),
            _ => TransitionResult.Fail("invalid_state_transition")
        };
    }

    private static bool ValidateRequest(OrganizationLifecycleRequest request, out string action)
    {
        action = request.Action?.Trim().ToLowerInvariant() ?? string.Empty;
        return action is "submit" or "approve" or "activate" or "suspend" or "merge" or "close"
            && !string.IsNullOrWhiteSpace(request.Reason)
            && request.Reason.Trim().Length <= 256;
    }

    private static RegistryAuditEvent CreateAudit(
        string recordType,
        Guid recordId,
        Guid actorId,
        RegistryStatus previous,
        RegistryStatus current,
        string action,
        string reason,
        Guid? relatedId,
        string? correlationId,
        DateTimeOffset occurredAt) => new()
    {
        Id = Guid.NewGuid(),
        RecordType = recordType,
        RecordId = recordId.ToString("D"),
        Action = action,
        ActorUserId = actorId,
        PreviousStatus = previous,
        NewStatus = current,
        ReasonCode = $"organization_{action}",
        Reason = reason.Trim(),
        RelatedRecordId = relatedId?.ToString("D"),
        CorrelationId = string.IsNullOrWhiteSpace(correlationId)
            ? null
            : correlationId[..Math.Min(64, correlationId.Length)],
        OccurredAt = occurredAt
    };

    private static Guid? ActorId(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
        && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private sealed record TransitionResult(bool Succeeded, RegistryStatus Status, string Action, Guid? RelatedId, string? Error)
    {
        public static TransitionResult Success(RegistryStatus status, string action, Guid? relatedId = null) =>
            new(true, status, action, relatedId, null);
        public static TransitionResult Fail(string error) =>
            new(false, default, string.Empty, null, error);
    }
}
