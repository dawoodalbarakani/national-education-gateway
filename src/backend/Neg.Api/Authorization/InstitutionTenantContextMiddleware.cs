using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Authorization;

public sealed class InstitutionTenantContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        InstitutionTenantContext tenantContext,
        IServiceProvider services)
    {
        var cancellationToken = context.RequestAborted;
        if (!context.Request.Path.StartsWithSegments("/api/v1/institutions"))
        {
            await next(context);
            return;
        }

        var routeValue = context.GetRouteValue("institutionId")?.ToString();
        if (string.IsNullOrWhiteSpace(routeValue))
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(routeValue, out var institutionId) || institutionId == Guid.Empty)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var userValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (context.User.Identity?.IsAuthenticated != true || !Guid.TryParse(userValue, out var userId))
        {
            await next(context);
            return;
        }

        var database = services.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var hasActiveInstitution = await database.EducationalInstitutions
            .AsNoTracking()
            .AnyAsync(institution =>
                institution.Id == institutionId
                && institution.Status == RegistryStatus.Active
                && institution.ValidFrom <= today
                && (institution.ValidTo == null || institution.ValidTo >= today),
                cancellationToken);

        if (!hasActiveInstitution)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var hasActiveMembership = await database.InstitutionMemberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(membership =>
                membership.UserId == userId
                && membership.InstitutionId == institutionId
                && membership.Status == InstitutionMembershipStatus.Active
                && membership.ValidFrom <= now
                && (membership.ExpiresAt == null || membership.ExpiresAt > now),
                cancellationToken);

        if (!hasActiveMembership)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        tenantContext.Bind(institutionId, userId);
        await next(context);
    }
}
