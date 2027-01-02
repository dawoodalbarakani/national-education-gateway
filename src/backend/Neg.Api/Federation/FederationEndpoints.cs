using Neg.Api.Security;
using Microsoft.AspNetCore.Http;

namespace Neg.Api.Federation;

public static class FederationEndpoints
{
    public static IEndpointRouteBuilder MapFederationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/federation")
            .WithTags("Federation Hub");

        group.MapPost("/token", async (
            FederationTokenRequest request,
            IFederationPartnerService service,
            CancellationToken ct) =>
        {
            var result = await service.IssueTokenAsync(request, ct);
            return ToResult(result);
        }).WithName("IssueFederationAccessToken")
            .Produces<RateLimitExceededResponse>(StatusCodes.Status429TooManyRequests);

        group.MapGet("/contracts", (
            IFederationContext federation,
            IFederationExchangeService service) =>
        {
            if (!federation.IsAuthenticated)
                return Results.Unauthorized();
            if (!federation.HasScope("contracts:read"))
                return Results.Forbid();
            return Results.Ok(service.GetContractCatalog());
        }).WithName("GetFederationContractCatalog");

        group.MapPost("/exchanges", async (
            FederationExchangeRequest request,
            HttpContext http,
            IFederationExchangeService service,
            CancellationToken ct) =>
        {
            var version = http.Request.Headers["X-NEG-Contract-Version"].ToString();
            var result = await service.SubmitAsync(request, version, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("SubmitFederationExchange");

        group.MapGet("/exchanges/{exchangeId:guid}", async (
            Guid exchangeId,
            IFederationExchangeService service,
            CancellationToken ct) =>
        {
            var result = await service.GetAsync(exchangeId, ct);
            return ToResult(result);
        }).WithName("GetFederationExchange");

        return endpoints;
    }

    private static IResult ToResult<T>(FederationOperationResult<T> result) =>
        result.Data is not null
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode ?? "federation_operation_failed" },
                statusCode: result.StatusCode);
}
