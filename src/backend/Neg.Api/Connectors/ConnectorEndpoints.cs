using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Neg.Api.Connectors;

public static class ConnectorEndpoints
{
    public static IEndpointRouteBuilder MapConnectorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/institutions/{institutionId:guid}/connectors")
            .WithTags("Integration Connector Lifecycle")
            .RequireAuthorization();

        group.MapGet("/contracts", (IConnectorService service) =>
            Results.Ok(service.GetContractCatalog()))
            .WithName("GetConnectorContractCatalog");

        group.MapPost("/", async (
            Guid institutionId,
            CreateConnectorRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateAsync(principal, institutionId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("CreateIntegrationConnector");

        group.MapGet("/", async (
            Guid institutionId,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.ListAsync(principal, institutionId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListIntegrationConnectors");

        group.MapGet("/{connectorId:guid}", async (
            Guid institutionId,
            Guid connectorId,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.GetAsync(principal, institutionId, connectorId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("GetIntegrationConnector");

        group.MapPut("/{connectorId:guid}/configuration", async (
            Guid institutionId,
            Guid connectorId,
            ConfigureConnectorRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.ConfigureAsync(principal, institutionId, connectorId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ConfigureIntegrationConnector");

        group.MapPost("/{connectorId:guid}/health-checks", async (
            Guid institutionId,
            Guid connectorId,
            RecordConnectorHealthRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.RecordHealthAsync(principal, institutionId, connectorId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("RecordIntegrationConnectorHealth");

        group.MapGet("/{connectorId:guid}/health-checks", async (
            Guid institutionId,
            Guid connectorId,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.ListHealthAsync(principal, institutionId, connectorId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListIntegrationConnectorHealth");

        group.MapGet("/{connectorId:guid}/audit-events", async (
            Guid institutionId,
            Guid connectorId,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.ListAuditAsync(principal, institutionId, connectorId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListIntegrationConnectorAuditEvents");

        group.MapPost("/{connectorId:guid}/enable", async (
            Guid institutionId,
            Guid connectorId,
            ConnectorTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.EnableAsync(principal, institutionId, connectorId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("EnableIntegrationConnector");

        group.MapPost("/{connectorId:guid}/disable", async (
            Guid institutionId,
            Guid connectorId,
            ConnectorTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.DisableAsync(principal, institutionId, connectorId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("DisableIntegrationConnector");

        group.MapPost("/{connectorId:guid}/retire", async (
            Guid institutionId,
            Guid connectorId,
            ConnectorTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IConnectorService service,
            CancellationToken ct) =>
        {
            var result = await service.RetireAsync(principal, institutionId, connectorId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("RetireIntegrationConnector");

        return endpoints;
    }

    private static IResult ToResult<T>(ConnectorOperationResult<T> result) =>
        result.Data is not null
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode ?? "connector_operation_failed" },
                statusCode: result.StatusCode);
}
