using Microsoft.AspNetCore.Http;

namespace Neg.Api.Federation;

public static class FederationPartnerEndpoints
{
    public static IEndpointRouteBuilder MapFederationPartnerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry/federation/partners")
            .WithTags("Federation Partner Administration")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapPost("/", async (
            CreateFederationPartnerRequest request,
            HttpContext http,
            IFederationPartnerService service,
            CancellationToken ct) =>
        {
            http.Response.Headers["Cache-Control"] = "no-store";
            var result = await service.CreatePartnerAsync(request, ct);
            return ToResult(result);
        }).WithName("CreateFederationPartner");

        group.MapGet("/", async (IFederationPartnerService service, CancellationToken ct) =>
        {
            var result = await service.ListPartnersAsync(ct);
            return ToResult(result);
        }).WithName("ListFederationPartners");

        group.MapPost("/{partnerId:guid}/suspend", async (
            Guid partnerId, IFederationPartnerService service, CancellationToken ct) =>
        {
            var result = await service.SuspendPartnerAsync(partnerId, ct);
            return ToResult(result);
        }).WithName("SuspendFederationPartner");

        group.MapPost("/{partnerId:guid}/activate", async (
            Guid partnerId, IFederationPartnerService service, CancellationToken ct) =>
        {
            var result = await service.ActivatePartnerAsync(partnerId, ct);
            return ToResult(result);
        }).WithName("ActivateFederationPartner");

        group.MapPost("/{partnerId:guid}/rotate-secret", async (
            Guid partnerId, HttpContext http, IFederationPartnerService service, CancellationToken ct) =>
        {
            http.Response.Headers["Cache-Control"] = "no-store";
            var result = await service.RotateSecretAsync(partnerId, ct);
            return ToResult(result);
        }).WithName("RotateFederationPartnerSecret");

        return endpoints;
    }

    private static IResult ToResult<T>(FederationOperationResult<T> result) =>
        result.Data is not null
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode ?? "federation_operation_failed" },
                statusCode: result.StatusCode);
}
