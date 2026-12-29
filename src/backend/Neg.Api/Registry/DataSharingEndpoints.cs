using System.Security.Claims;

namespace Neg.Api.Registry;

public static class DataSharingEndpoints
{
    public static IEndpointRouteBuilder MapDataSharingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/institutions/{institutionId:guid}/data-sharing")
            .WithTags("Data Governance and Sharing")
            .RequireAuthorization();

        group.MapPost("/requests", async (
            Guid institutionId,
            CreateDataSharingRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateRequestAsync(
                principal, institutionId, request, http.TraceIdentifier, ct);
            return result.StatusCode == StatusCodes.Status201Created && result.Data is not null
                ? Results.Created($"/api/v1/institutions/{institutionId}/data-sharing/requests/{result.Data.Id}", result.Data)
                : ToResult(result);
        }).WithName("CreateDataSharingRequest");

        group.MapGet("/requests", async (
            Guid institutionId,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.ListRequestsAsync(principal, institutionId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListDataSharingRequests");

        group.MapPost("/requests/{requestId:guid}/approve", async (
            Guid institutionId,
            Guid requestId,
            ReviewDataSharingRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.ReviewRequestAsync(
                principal, institutionId, requestId, true, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ApproveDataSharingRequest");

        group.MapPost("/requests/{requestId:guid}/deny", async (
            Guid institutionId,
            Guid requestId,
            ReviewDataSharingRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.ReviewRequestAsync(
                principal, institutionId, requestId, false, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("DenyDataSharingRequest");

        group.MapPost("/policies/{policyId:guid}/revoke", async (
            Guid institutionId,
            Guid policyId,
            RevokeDataSharingPolicyRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.RevokePolicyAsync(
                principal, institutionId, policyId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("RevokeDataSharingPolicy");

        group.MapPost("/evaluate", async (
            Guid institutionId,
            EvaluateDataSharingRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IInstitutionDataSharingService service,
            CancellationToken ct) =>
        {
            var result = await service.EvaluateAsync(
                principal, institutionId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("EvaluateDataSharingPolicy");

        return endpoints;
    }

    private static IResult ToResult<T>(DataSharingOperationResult<T> result) =>
        result.Data is not null
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode ?? "data_sharing_operation_failed" },
                statusCode: result.StatusCode);
}
