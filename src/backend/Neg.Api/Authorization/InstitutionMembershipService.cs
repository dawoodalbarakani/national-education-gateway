using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Identity;
using Neg.Api.Persistence;

namespace Neg.Api.Authorization;

public sealed class InstitutionMembershipService(
    NegDbContext database,
    UserManager<NegUser> userManager,
    IAuthorizationService authorizationService,
    IHttpContextAccessor httpContextAccessor,
    IInstitutionTenantContext tenantContext) : IInstitutionMembershipService
{
    public async Task<MembershipOperationResult<InstitutionMembershipDto>> CreateAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        CreateInstitutionMembershipRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (institutionId == Guid.Empty
            || request.UserId == Guid.Empty
            || request.ClearanceLevel is < 0 or > 4)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status400BadRequest, "invalid_membership_request");
        }

        if (!TenantMatches(actor, institutionId))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        }

        var actorId = GetActorId(actor);
        if (actorId is null || actorId == request.UserId)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status403Forbidden, "self_membership_creation_not_allowed");
        }

        var now = DateTimeOffset.UtcNow;
        var validFrom = request.ValidFrom ?? now;
        if (request.ExpiresAt is not null && request.ExpiresAt <= validFrom)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status400BadRequest, "invalid_membership_validity_period");
        }

        var resource = new InstitutionAuthorizationResource(
            institutionId,
            null,
            request.UserId,
            request.DepartmentId,
            request.ClearanceLevel,
            correlationId);

        if (!await IsAuthorizedAsync(actor, resource, "create", cancellationToken))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status403Forbidden, "membership_create_forbidden");
        }

        var targetUser = await userManager.FindByIdAsync(request.UserId.ToString());
        if (targetUser is null)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "target_user_not_found");
        }

        var duplicate = await database.InstitutionMemberships.AnyAsync(
            membership => membership.UserId == request.UserId
                && membership.InstitutionId == institutionId
                && membership.DepartmentId == request.DepartmentId
                && membership.Status != InstitutionMembershipStatus.Revoked,
            cancellationToken);

        if (duplicate)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status409Conflict, "membership_scope_already_exists");
        }

        var membership = new InstitutionMembership
        {
            Id = Guid.NewGuid(),
            UserId = request.UserId,
            InstitutionId = institutionId,
            Status = InstitutionMembershipStatus.Pending,
            DepartmentId = request.DepartmentId,
            ClearanceLevel = request.ClearanceLevel,
            ValidFrom = validFrom,
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = request.ExpiresAt
        };

        database.InstitutionMemberships.Add(membership);
        database.InstitutionMembershipLifecycleEvents.Add(new InstitutionMembershipLifecycleEvent
        {
            Id = Guid.NewGuid(),
            MembershipId = membership.Id,
            InstitutionId = institutionId,
            ActorUserId = actorId.Value,
            PreviousStatus = null,
            NewStatus = InstitutionMembershipStatus.Pending,
            EventType = "created",
            ReasonCode = "membership_created",
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = now
        });

        await database.SaveChangesAsync(cancellationToken);

        return Success(ToDto(membership), StatusCodes.Status201Created);
    }

    public async Task<MembershipOperationResult<IReadOnlyList<InstitutionMembershipDto>>> ListAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (institutionId == Guid.Empty)
        {
            return Failure<IReadOnlyList<InstitutionMembershipDto>>(
                StatusCodes.Status400BadRequest, "invalid_institution_id");
        }

        if (!TenantMatches(actor, institutionId))
        {
            return Failure<IReadOnlyList<InstitutionMembershipDto>>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        }

        var candidates = await database.InstitutionMemberships
            .AsNoTracking()
            .Where(membership => membership.InstitutionId == institutionId)
            .OrderByDescending(membership => membership.CreatedAt)
            .ToListAsync(cancellationToken);

        var visible = new List<InstitutionMembershipDto>();
        foreach (var membership in candidates)
        {
            var resource = ToAuthorizationResource(membership, correlationId);
            if (await IsAuthorizedAsync(actor, resource, "read", cancellationToken))
            {
                visible.Add(ToDto(membership));
            }
        }

        return Success<IReadOnlyList<InstitutionMembershipDto>>(visible, StatusCodes.Status200OK);
    }

    public async Task<MembershipOperationResult<InstitutionMembershipDto>> GetAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid membershipId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!TenantMatches(actor, institutionId))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        }

        var membership = await database.InstitutionMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == membershipId && candidate.InstitutionId == institutionId,
                cancellationToken);

        if (membership is null)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "membership_not_found");
        }

        if (!await IsAuthorizedAsync(actor, ToAuthorizationResource(membership, correlationId), "read", cancellationToken))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "membership_not_found");
        }

        return Success(ToDto(membership), StatusCodes.Status200OK);
    }

    public async Task<MembershipOperationResult<InstitutionMembershipDto>> TransitionAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid membershipId,
        InstitutionMembershipStatus targetStatus,
        string? reason,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!TenantMatches(actor, institutionId))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        }

        var membership = await database.InstitutionMemberships
            .SingleOrDefaultAsync(
                candidate => candidate.Id == membershipId && candidate.InstitutionId == institutionId,
                cancellationToken);

        if (membership is null)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status404NotFound, "membership_not_found");
        }

        var actorId = GetActorId(actor);
        if (actorId is null || actorId == membership.UserId)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status403Forbidden, "self_membership_administration_not_allowed");
        }

        var transition = GetTransition(membership.Status, targetStatus);
        if (transition is null)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status409Conflict, "invalid_membership_state_transition");
        }

        if (targetStatus is InstitutionMembershipStatus.Suspended or InstitutionMembershipStatus.Revoked
            && string.IsNullOrWhiteSpace(reason))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status400BadRequest, "membership_transition_reason_required");
        }

        if (reason?.Length > 256)
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status400BadRequest, "membership_transition_reason_too_long");
        }

        if (!await IsAuthorizedAsync(
            actor,
            ToAuthorizationResource(membership, correlationId),
            transition.Value.Action,
            cancellationToken))
        {
            return Failure<InstitutionMembershipDto>(StatusCodes.Status403Forbidden, "membership_transition_forbidden");
        }

        var now = DateTimeOffset.UtcNow;
        var previousStatus = membership.Status;
        membership.Status = targetStatus;
        membership.UpdatedAt = now;
        if (targetStatus == InstitutionMembershipStatus.Revoked)
        {
            membership.RevokedAt = now;
            membership.RevokedByUserId = actorId.Value;
        }

        database.InstitutionMembershipLifecycleEvents.Add(new InstitutionMembershipLifecycleEvent
        {
            Id = Guid.NewGuid(),
            MembershipId = membership.Id,
            InstitutionId = membership.InstitutionId,
            ActorUserId = actorId.Value,
            PreviousStatus = previousStatus,
            NewStatus = targetStatus,
            EventType = transition.Value.EventType,
            ReasonCode = transition.Value.ReasonCode,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = now
        });

        await database.SaveChangesAsync(cancellationToken);

        return Success(ToDto(membership), StatusCodes.Status200OK);
    }

    private async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal actor,
        InstitutionAuthorizationResource resource,
        string action,
        CancellationToken cancellationToken)
    {
        var result = await authorizationService.AuthorizeAsync(
            actor,
            resource,
            new InstitutionPermissionRequirement("memberships", action));
        return result.Succeeded;
    }

    private static (string Action, string EventType, string ReasonCode)? GetTransition(
        InstitutionMembershipStatus current,
        InstitutionMembershipStatus target)
    {
        if (current == InstitutionMembershipStatus.Revoked)
        {
            return null;
        }

        return (current, target) switch
        {
            (InstitutionMembershipStatus.Pending, InstitutionMembershipStatus.Active) =>
                ("activate", "activated", "membership_activated"),
            (InstitutionMembershipStatus.Suspended, InstitutionMembershipStatus.Active) =>
                ("activate", "reactivated", "membership_reactivated"),
            (InstitutionMembershipStatus.Active, InstitutionMembershipStatus.Suspended) =>
                ("suspend", "suspended", "membership_suspended"),
            (InstitutionMembershipStatus.Pending or InstitutionMembershipStatus.Active or InstitutionMembershipStatus.Suspended,
                InstitutionMembershipStatus.Revoked) =>
                ("revoke", "revoked", "membership_revoked"),
            _ => null
        };
    }

    private bool TenantMatches(ClaimsPrincipal principal, Guid institutionId)
    {
        if (httpContextAccessor.HttpContext is null) return true;
        var actorId = GetActorId(principal);
        return actorId is not null
            && tenantContext.IsResolved
            && tenantContext.InstitutionId == institutionId
            && tenantContext.UserId == actorId;
    }

    private static Guid? GetActorId(ClaimsPrincipal actor) =>
        Guid.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            && actor.Identity?.IsAuthenticated == true
                ? actorId
                : null;

    private static InstitutionAuthorizationResource ToAuthorizationResource(
        InstitutionMembership membership,
        string? correlationId) =>
        new(
            membership.InstitutionId,
            membership.Id,
            membership.UserId,
            membership.DepartmentId,
            membership.ClearanceLevel,
            correlationId);

    private static InstitutionMembershipDto ToDto(InstitutionMembership membership) =>
        new(
            membership.Id,
            membership.UserId,
            membership.InstitutionId,
            membership.Status,
            membership.DepartmentId,
            membership.ClearanceLevel,
            membership.ValidFrom,
            membership.CreatedAt,
            membership.UpdatedAt,
            membership.ExpiresAt,
            membership.RevokedAt);

    private static MembershipOperationResult<T> Success<T>(T data, int statusCode) =>
        new(statusCode, data);

    private static MembershipOperationResult<T> Failure<T>(int statusCode, string errorCode) =>
        new(statusCode, default, errorCode);

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];
}
