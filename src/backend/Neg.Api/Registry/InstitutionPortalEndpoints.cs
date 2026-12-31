using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static class InstitutionPortalEndpoints
{
    public static IEndpointRouteBuilder MapInstitutionPortalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/portal/institutions")
            .WithTags("Institution Portal")
            .RequireAuthorization();

        group.MapGet("/{code}/summary", async (
            string code,
            ClaimsPrincipal principal,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var userValue = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userValue, out var userId) || userId == Guid.Empty)
                return Results.Unauthorized();

            var normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length is < 2 or > 32)
                return Results.NotFound();

            var institution = await database.EducationalInstitutions
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Code == normalizedCode, cancellationToken);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (institution is null
                || institution.Status != RegistryStatus.Active
                || institution.ValidFrom > today
                || institution.ValidTo is not null && institution.ValidTo < today)
                return Results.NotFound();

            // Membership tables are FORCE-RLS protected. Resolve exactly one tenant
            // from the public registry, then scope every membership read to it.
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.tenant_id', {institution.Id.ToString("D")}, true)",
                cancellationToken);

            var now = DateTimeOffset.UtcNow;
            var membership = await database.InstitutionMemberships
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleOrDefaultAsync(item =>
                    item.UserId == userId
                    && item.InstitutionId == institution.Id
                    && item.Status == InstitutionMembershipStatus.Active
                    && item.ValidFrom <= now
                    && (item.ExpiresAt == null || item.ExpiresAt > now),
                    cancellationToken);

            if (membership is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                // Do not reveal whether a code exists to a user without membership.
                return Results.NotFound();
            }

            var activeMembershipCount = await database.InstitutionMemberships
                .IgnoreQueryFilters()
                .AsNoTracking()
                .CountAsync(item =>
                    item.InstitutionId == institution.Id
                    && item.Status == InstitutionMembershipStatus.Active
                    && item.ValidFrom <= now
                    && (item.ExpiresAt == null || item.ExpiresAt > now),
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return Results.Ok(new
            {
                institution = new
                {
                    institution.Id,
                    institution.Code,
                    institution.DisplayName,
                    institution.OfficialName,
                    status = institution.Status.ToString()
                },
                membership = new
                {
                    membership.Id,
                    membership.ClearanceLevel,
                    membership.DepartmentId,
                    membership.ValidFrom,
                    membership.ExpiresAt
                },
                workforce = new { activeMemberships = activeMembershipCount },
                canViewReports = principal.IsInRole("InstitutionAdministrator"),
                generatedAt = DateTimeOffset.UtcNow
            });
        })
        .WithName("GetInstitutionPortalSummary")
        .WithSummary("Returns the authenticated member's institution workspace summary within a verified tenant scope.");

        return endpoints;
    }
}
