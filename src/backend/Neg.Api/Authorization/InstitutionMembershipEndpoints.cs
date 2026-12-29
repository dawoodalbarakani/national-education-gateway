using System.Security.Claims;

namespace Neg.Api.Authorization;

public static class InstitutionMembershipEndpoints
{
    public static IEndpointRouteBuilder MapInstitutionMembershipEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/institutions/{institutionId:guid}/memberships")
            .WithTags("Institution Memberships")
            .RequireAuthorization();

        group.MapPost("/", async (
            Guid institutionId,
            CreateInstitutionMembershipRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.CreateAsync(
                principal,
                institutionId,
                request,
                httpContext.TraceIdentifier,
                cancellationToken);

            if (result.Succeeded && result.Data is not null)
            {
                return Results.Created(
                    $"/api/v1/institutions/{institutionId}/memberships/{result.Data.Id}",
                    result.Data);
            }

            return ToResult(result);
        })
        .WithName("CreateInstitutionMembership");

        group.MapGet("/", async (
            Guid institutionId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.ListAsync(
                principal,
                institutionId,
                httpContext.TraceIdentifier,
                cancellationToken);
            return ToResult(result);
        })
        .WithName("ListInstitutionMemberships");

        group.MapGet("/{membershipId:guid}", async (
            Guid institutionId,
            Guid membershipId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.GetAsync(
                principal,
                institutionId,
                membershipId,
                httpContext.TraceIdentifier,
                cancellationToken);
            return ToResult(result);
        })
        .WithName("GetInstitutionMembership");

        group.MapPost("/{membershipId:guid}/activate", async (
            Guid institutionId,
            Guid membershipId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.TransitionAsync(
                principal,
                institutionId,
                membershipId,
                InstitutionMembershipStatus.Active,
                null,
                httpContext.TraceIdentifier,
                cancellationToken);
            return ToResult(result);
        })
        .WithName("ActivateInstitutionMembership");

        group.MapPost("/{membershipId:guid}/suspend", async (
            Guid institutionId,
            Guid membershipId,
            InstitutionMembershipTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.TransitionAsync(
                principal,
                institutionId,
                membershipId,
                InstitutionMembershipStatus.Suspended,
                request.Reason,
                httpContext.TraceIdentifier,
                cancellationToken);
            return ToResult(result);
        })
        .WithName("SuspendInstitutionMembership");

        group.MapPost("/{membershipId:guid}/revoke", async (
            Guid institutionId,
            Guid membershipId,
            InstitutionMembershipTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            IInstitutionMembershipService memberships,
            CancellationToken cancellationToken) =>
        {
            var result = await memberships.TransitionAsync(
                principal,
                institutionId,
                membershipId,
                InstitutionMembershipStatus.Revoked,
                request.Reason,
                httpContext.TraceIdentifier,
                cancellationToken);
            return ToResult(result);
        })
        .WithName("RevokeInstitutionMembership");

        return endpoints;
    }

    private static IResult ToResult<T>(MembershipOperationResult<T> result) =>
        result.Succeeded
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode }, statusCode: result.StatusCode);
}
