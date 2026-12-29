using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Neg.Api.Imports;

public static class ImportEndpoints
{
    public static IEndpointRouteBuilder MapImportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/institutions/{institutionId:guid}/imports")
            .WithTags("Institution Data Imports")
            .RequireAuthorization();

        group.MapGet("/contracts", (IImportService service) =>
            Results.Ok(service.GetContractCatalog()))
            .WithName("GetImportContractCatalog");

        group.MapPost("/", async (
            Guid institutionId,
            CreateImportBatchRequest request,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.CreateBatchAsync(principal, institutionId, request, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("CreateImportBatch");

        group.MapGet("/", async (
            Guid institutionId,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.ListBatchesAsync(principal, institutionId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListImportBatches");

        group.MapGet("/{batchId:guid}", async (
            Guid institutionId,
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.GetBatchAsync(principal, institutionId, batchId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("GetImportBatch");

        group.MapPost("/{batchId:guid}/process", async (
            Guid institutionId,
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.ProcessBatchAsync(principal, institutionId, batchId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ProcessImportBatch");

        group.MapPost("/{batchId:guid}/retry", async (
            Guid institutionId,
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.RetryFailedAsync(principal, institutionId, batchId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("RetryFailedImportRecords");

        group.MapGet("/{batchId:guid}/attempts", async (
            Guid institutionId,
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext http,
            IImportService service,
            CancellationToken ct) =>
        {
            var result = await service.ListAttemptsAsync(principal, institutionId, batchId, http.TraceIdentifier, ct);
            return ToResult(result);
        }).WithName("ListImportAttempts");

        return endpoints;
    }

    private static IResult ToResult<T>(ImportOperationResult<T> result) =>
        result.Data is not null
            ? Results.Json(result.Data, statusCode: result.StatusCode)
            : Results.Json(new { error = result.ErrorCode ?? "import_operation_failed" },
                statusCode: result.StatusCode);
}
