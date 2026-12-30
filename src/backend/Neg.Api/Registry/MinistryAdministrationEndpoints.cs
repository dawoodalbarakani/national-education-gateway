using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class MinistryAdministrationEndpoints
{
    public static IEndpointRouteBuilder MapMinistryAdministrationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/portal/ministries/{code}/administration")
            .WithTags("Ministry Administration")
            .RequireAuthorization();

        group.MapGet("/memberships", ListMembershipsAsync)
            .WithName("ListMinistryMemberships");
        group.MapPatch("/memberships/{membershipId:guid}", UpdateMembershipAsync)
            .WithName("UpdateMinistryMembership");
        group.MapGet("/institutions", ListInstitutionsAsync)
            .WithName("ListMinistryInstitutions");

        return endpoints;
    }

    private static async Task<IResult> ListMembershipsAsync(
        string code, ClaimsPrincipal principal, NegDbContext database, CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var actorId)) return Results.Unauthorized();
        var ministry = await FindActiveMinistryAsync(database, code, ct);
        if (ministry is null) return Results.NotFound();

        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        await SetMinistryScopeAsync(database, ministry.Id, ct);
        var actor = await FindActiveMembershipAsync(database, ministry.Id, actorId, ct);
        if (actor is null) return Results.NotFound();
        if (actor.Role != MinistryPortalRole.MinistryAdministrator) return Results.Forbid();

        var rows = await (from membership in database.MinistryMemberships.AsNoTracking()
                          join user in database.Users.AsNoTracking() on membership.UserId equals user.Id
                          where membership.MinistryAuthorityId == ministry.Id
                          orderby membership.CreatedAt descending
                          select new
                          {
                              membership.Id, membership.UserId, username = user.UserName,
                              role = membership.Role.ToString(), status = membership.Status.ToString(),
                              membership.ValidFrom, membership.ExpiresAt, membership.RevokedAt,
                              membership.CreatedAt, membership.UpdatedAt
                          }).Take(200).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(new { ministry = new { ministry.Id, ministry.Code, ministry.Name }, memberships = rows });
    }

    private static async Task<IResult> UpdateMembershipAsync(
        string code, Guid membershipId, UpdateMinistryMembershipRequest request,
        ClaimsPrincipal principal, HttpContext http, NegDbContext database, CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var actorId)) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 160
            || request.Role is null && request.Status is null)
            return Results.BadRequest(new { error = "invalid_membership_update" });
        if (request.Role is not null && request.Role is not (MinistryPortalRole.MinistryViewer or MinistryPortalRole.MinistryDataSteward))
            return Results.Forbid();
        if (request.Status is not null && request.Status is not (MinistryMembershipStatus.Active or MinistryMembershipStatus.Suspended or MinistryMembershipStatus.Revoked))
            return Results.BadRequest(new { error = "unsupported_membership_status" });

        var ministry = await FindActiveMinistryAsync(database, code, ct);
        if (ministry is null) return Results.NotFound();
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await SetMinistryScopeAsync(database, ministry.Id, ct);
        var actor = await FindActiveMembershipAsync(database, ministry.Id, actorId, ct);
        if (actor is null) return Results.NotFound();
        if (actor.Role != MinistryPortalRole.MinistryAdministrator) return Results.Forbid();

        var target = await database.MinistryMemberships
            .SingleOrDefaultAsync(item => item.Id == membershipId && item.MinistryAuthorityId == ministry.Id, ct);
        if (target is null) return Results.NotFound();
        if (target.UserId == actorId || target.Role == MinistryPortalRole.MinistryAdministrator)
            return Results.Conflict(new { error = "protected_ministry_administrator" });
        if (target.Status == MinistryMembershipStatus.Revoked)
            return Results.Conflict(new { error = "revoked_membership_is_terminal" });
        if (target.Status == MinistryMembershipStatus.Pending)
            return Results.Conflict(new { error = "pending_membership_requires_national_provisioning" });

        var now = DateTimeOffset.UtcNow;
        var previousStatus = target.Status;
        var previousRole = target.Role;
        if ((request.Role is null || request.Role == previousRole)
            && (request.Status is null || request.Status == previousStatus))
            return Results.Conflict(new { error = "membership_no_change" });
        if (request.Role is { } newRole) target.Role = newRole;
        if (request.Status is { } newStatus)
        {
            if (previousStatus == MinistryMembershipStatus.Pending)
                return Results.Conflict(new { error = "pending_membership_requires_national_provisioning" });
            if (newStatus == MinistryMembershipStatus.Active && previousStatus != MinistryMembershipStatus.Suspended)
                return Results.Conflict(new { error = "only_suspended_memberships_can_be_reactivated" });
            target.Status = newStatus;
            target.RevokedAt = newStatus == MinistryMembershipStatus.Revoked ? now : null;
        }
        target.UpdatedAt = now;

        database.RegistryAuditEvents.Add(new RegistryAuditEvent
        {
            Id = Guid.NewGuid(), RecordType = "MinistryMembership", RecordId = target.Id.ToString("D"),
            Action = request.Role is not null && request.Status is not null ? "RoleAndStatusChanged"
                : request.Role is not null ? "RoleChanged" : "StatusChanged", ActorUserId = actorId,
            PreviousStatus = previousStatus == MinistryMembershipStatus.Active ? RegistryStatus.Active : RegistryStatus.Suspended,
            NewStatus = target.Status switch
            {
                MinistryMembershipStatus.Active => RegistryStatus.Active,
                MinistryMembershipStatus.Suspended => RegistryStatus.Suspended,
                _ => null
            },
            ReasonCode = "ministry_membership_administration",
            Reason = $"{request.Reason.Trim()} | role:{previousRole}->{target.Role} | status:{previousStatus}->{target.Status}",
            CorrelationId = http.TraceIdentifier[..Math.Min(64, http.TraceIdentifier.Length)], OccurredAt = now
        });
        try
        {
            await database.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception exception) when (exception is DbUpdateException
            || exception is Npgsql.PostgresException { SqlState: "40001" or "40P01" })
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { error = "membership_update_conflict" });
        }

        return Results.Ok(new
        {
            target.Id, target.UserId, role = target.Role.ToString(), status = target.Status.ToString(),
            target.ValidFrom, target.ExpiresAt, target.RevokedAt, target.UpdatedAt,
            previousRole = previousRole.ToString(), previousStatus = previousStatus.ToString()
        });
    }

    private static async Task<IResult> ListInstitutionsAsync(
        string code, ClaimsPrincipal principal, NegDbContext database, CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var actorId)) return Results.Unauthorized();
        var ministry = await FindActiveMinistryAsync(database, code, ct);
        if (ministry is null) return Results.NotFound();
        await using var transaction = await database.Database.BeginTransactionAsync(ct);
        await SetMinistryScopeAsync(database, ministry.Id, ct);
        var actor = await FindActiveMembershipAsync(database, ministry.Id, actorId, ct);
        if (actor is null) return Results.NotFound();

        var institutions = await database.EducationalInstitutions.AsNoTracking()
            .Where(item => item.MinistryAuthorityId == ministry.Id)
            .OrderBy(item => item.Code)
            .Select(item => new
            {
                item.Id, item.Code, item.DisplayName, item.OfficialName,
                status = item.Status.ToString(), ownershipType = item.OwnershipType.ToString(),
                item.AdministrativeUnitId, item.ValidFrom, item.ValidTo
            }).Take(500).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(new { ministry = new { ministry.Id, ministry.Code, ministry.Name }, institutions });
    }

    private static Task<MinistryAuthority?> FindActiveMinistryAsync(NegDbContext database, string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToUpperInvariant();
        if (normalized.Length is < 2 or > 32) return Task.FromResult<MinistryAuthority?>(null);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return database.MinistryAuthorities.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Code == normalized && item.Status == RegistryStatus.Active
            && item.ValidFrom <= today && (item.ValidTo == null || item.ValidTo >= today)
            && item.MergedIntoId == null, ct);
    }

    private static Task<MinistryMembership?> FindActiveMembershipAsync(
        NegDbContext database, Guid ministryId, Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return database.MinistryMemberships.AsNoTracking().SingleOrDefaultAsync(item =>
            item.MinistryAuthorityId == ministryId && item.UserId == userId
            && item.Status == MinistryMembershipStatus.Active
            && item.ValidFrom <= now && (item.ExpiresAt == null || item.ExpiresAt > now), ct);
    }

    private static Task<int> SetMinistryScopeAsync(NegDbContext database, Guid ministryId, CancellationToken ct) =>
        database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)", ct);

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
}

public sealed record UpdateMinistryMembershipRequest(MinistryPortalRole? Role, MinistryMembershipStatus? Status, string Reason);
