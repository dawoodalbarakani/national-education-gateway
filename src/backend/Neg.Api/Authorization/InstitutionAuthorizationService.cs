using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Authorization;

public sealed partial class InstitutionAuthorizationService(
    NegDbContext database) : IInstitutionAuthorizationService
{
    private static readonly Regex ValidResourceName = ResourceNamePattern();

    public async Task<InstitutionAuthorizationDecision> EvaluateAsync(
        ClaimsPrincipal principal,
        InstitutionAuthorizationResource resource,
        string resourceType,
        string action,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var userIdValue = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var userId = principal.Identity?.IsAuthenticated == true
            && Guid.TryParse(userIdValue, out var parsedUserId)
                ? parsedUserId
                : (Guid?)null;

        if (userId is null)
        {
            return await RecordDecisionAsync(
                userId, resource, resourceType, action, null, false, "unauthenticated", now, cancellationToken);
        }

        if (resource.InstitutionId == Guid.Empty
            || string.IsNullOrWhiteSpace(resourceType)
            || string.IsNullOrWhiteSpace(action)
            || !ValidResourceName.IsMatch(resourceType)
            || !ValidResourceName.IsMatch(action)
            || resource.ClassificationLevel is < 0 or > 4)
        {
            return await RecordDecisionAsync(
                userId, resource, resourceType, action, null, false, "invalid_authorization_context", now, cancellationToken);
        }

        var membership = await database.InstitutionMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.UserId == userId
                    && candidate.InstitutionId == resource.InstitutionId
                    && candidate.Status == InstitutionMembershipStatus.Active
                    && (candidate.ExpiresAt == null || candidate.ExpiresAt > now),
                cancellationToken);

        if (membership is null)
        {
            return await RecordDecisionAsync(
                userId, resource, resourceType, action, null, false, "no_active_institution_membership", now, cancellationToken);
        }

        if (membership.DepartmentId is not null
            && membership.DepartmentId != resource.DepartmentId)
        {
            return await RecordDecisionAsync(
                userId, resource, resourceType, action, null, false, "department_scope_mismatch", now, cancellationToken);
        }

        if (resource.ClassificationLevel > membership.ClearanceLevel)
        {
            return await RecordDecisionAsync(
                userId, resource, resourceType, action, null, false, "insufficient_clearance", now, cancellationToken);
        }

        var accessScope = resource.OwnerUserId == userId ? "own" : "any";
        var scopedPermission = $"{resourceType}:{action}:{accessScope}";
        var institutionWidePermission = $"{resourceType}:{action}:any";

        var hasPermission = await (
            from assignment in database.MembershipRoles.AsNoTracking()
            join grant in database.RolePermissions.AsNoTracking()
                on new { assignment.RoleId, assignment.InstitutionId }
                equals new { grant.RoleId, grant.InstitutionId }
            where assignment.MembershipId == membership.Id
                && assignment.InstitutionId == resource.InstitutionId
                && (grant.Permission == scopedPermission
                    || (accessScope == "own" && grant.Permission == institutionWidePermission))
            select grant.RoleId)
            .AnyAsync(cancellationToken);

        return await RecordDecisionAsync(
            userId,
            resource,
            resourceType,
            action,
            scopedPermission,
            hasPermission,
            hasPermission ? "permission_granted" : "permission_not_granted",
            now,
            cancellationToken);
    }

    private async Task<InstitutionAuthorizationDecision> RecordDecisionAsync(
        Guid? userId,
        InstitutionAuthorizationResource resource,
        string resourceType,
        string action,
        string? permissionKey,
        bool allowed,
        string reasonCode,
        DateTimeOffset evaluatedAt,
        CancellationToken cancellationToken)
    {
        database.AuthorizationDecisionAudits.Add(new AuthorizationDecisionAudit
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            InstitutionId = resource.InstitutionId == Guid.Empty ? null : resource.InstitutionId,
            ResourceId = resource.ResourceId,
            ResourceType = Limit(resourceType, 64),
            Action = Limit(action, 64),
            PermissionKey = permissionKey is null ? null : Limit(permissionKey, 160),
            Allowed = allowed,
            ReasonCode = reasonCode,
            CorrelationId = string.IsNullOrWhiteSpace(resource.CorrelationId)
                ? null
                : Limit(resource.CorrelationId, 64),
            EvaluatedAt = evaluatedAt
        });

        await database.SaveChangesAsync(cancellationToken);

        return new InstitutionAuthorizationDecision(allowed, reasonCode, permissionKey, evaluatedAt);
    }

    private static string Limit(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? string.Empty : value[..Math.Min(value.Length, maxLength)];

    [GeneratedRegex("^[a-z][a-z0-9.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ResourceNamePattern();
}
