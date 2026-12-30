using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class MinistryPortalEndpoints
{
    public static IEndpointRouteBuilder MapMinistryPortalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var portal = endpoints.MapGroup("/api/v1/portal/ministries")
            .WithTags("Ministry Portal")
            .RequireAuthorization();

        portal.MapGet("/{code}/summary", async (
            string code, ClaimsPrincipal principal, NegDbContext database, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserId(principal, out var userId)) return Results.Unauthorized();
            var normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length is < 2 or > 32) return Results.NotFound();

            var ministry = await database.MinistryAuthorities.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Code == normalizedCode, cancellationToken);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (ministry is null || ministry.Status != RegistryStatus.Active
                || ministry.ValidFrom > today || ministry.ValidTo is not null && ministry.ValidTo < today
                || ministry.MergedIntoId is not null)
                return Results.NotFound();

            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.ministry_id', {ministry.Id.ToString("D")}, true)", cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var membership = await database.MinistryMemberships.AsNoTracking()
                .SingleOrDefaultAsync(item => item.UserId == userId
                    && item.MinistryAuthorityId == ministry.Id
                    && item.Status == MinistryMembershipStatus.Active
                    && item.ValidFrom <= now && (item.ExpiresAt == null || item.ExpiresAt > now), cancellationToken);
            if (membership is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.NotFound();
            }

            var institutionCounts = await database.EducationalInstitutions.AsNoTracking()
                .Where(item => item.MinistryAuthorityId == ministry.Id)
                .GroupBy(_ => 1)
                .Select(group => new
                {
                    Total = group.Count(),
                    Active = group.Count(item => item.Status == RegistryStatus.Active)
                })
                .SingleOrDefaultAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.Ok(new
            {
                ministry = new { ministry.Id, ministry.Code, ministry.Name, status = ministry.Status.ToString() },
                membership = new { role = membership.Role.ToString(), status = membership.Status.ToString(), membership.ValidFrom, membership.ExpiresAt },
                institutions = new { total = institutionCounts?.Total ?? 0, active = institutionCounts?.Active ?? 0 },
                generatedAt = DateTimeOffset.UtcNow
            });
        })
        .WithName("GetMinistryPortalSummary")
        .WithSummary("Returns a verified ministry member's authority-scoped workspace summary.");

        var administration = endpoints.MapGroup("/api/v1/admin/ministries/{ministryId:guid}/memberships")
            .WithTags("National Ministry Membership Administration")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        administration.MapPost("/", async (
            Guid ministryId, CreateMinistryMembershipRequest request, ClaimsPrincipal principal,
            NegDbContext database, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserId(principal, out var actorId)) return Results.Unauthorized();
            if (request.UserId == Guid.Empty || !Enum.IsDefined(request.Role)
                || request.ExpiresAt is not null && request.ExpiresAt <= DateTimeOffset.UtcNow)
                return Results.BadRequest(new { error = "invalid_membership_request" });

            var ministry = await database.MinistryAuthorities.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == ministryId && item.Status == RegistryStatus.Active, cancellationToken);
            if (ministry is null) return Results.NotFound();
            if (!await database.Users.AnyAsync(user => user.Id == request.UserId, cancellationToken))
                return Results.NotFound(new { error = "user_not_found" });
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)", cancellationToken);
            var duplicate = await database.MinistryMemberships.AsNoTracking()
                .AnyAsync(item => item.UserId == request.UserId && item.MinistryAuthorityId == ministryId
                    && item.Status != MinistryMembershipStatus.Revoked, cancellationToken);
            if (duplicate)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { error = "membership_already_exists" });
            }

            var membership = new MinistryMembership
            {
                Id = Guid.NewGuid(), UserId = request.UserId, MinistryAuthorityId = ministryId,
                Role = request.Role, Status = MinistryMembershipStatus.Active,
                ValidFrom = DateTimeOffset.UtcNow, ExpiresAt = request.ExpiresAt,
                CreatedByUserId = actorId
            };
            database.MinistryMemberships.Add(membership);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(), RecordType = "MinistryMembership", RecordId = membership.Id.ToString("D"),
                Action = "Created", ActorUserId = actorId, NewStatus = RegistryStatus.Active,
                ReasonCode = "national_administrator_grant", OccurredAt = DateTimeOffset.UtcNow
            });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.Created($"/api/v1/admin/ministries/{ministryId}/memberships/{membership.Id}", new
            {
                membership.Id, membership.UserId, membership.MinistryAuthorityId,
                role = membership.Role.ToString(), status = membership.Status.ToString(), membership.ValidFrom, membership.ExpiresAt
            });
        })
        .WithName("CreateMinistryMembership");

        return endpoints;
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
}

public sealed record CreateMinistryMembershipRequest(Guid UserId, MinistryPortalRole Role, DateTimeOffset? ExpiresAt);
