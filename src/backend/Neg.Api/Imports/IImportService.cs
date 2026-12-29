using System.Security.Claims;

namespace Neg.Api.Imports;

public interface IImportService
{
    Task<ImportOperationResult<ImportBatchDetailsDto>> CreateBatchAsync(
        ClaimsPrincipal actor, Guid institutionId, CreateImportBatchRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ImportOperationResult<IReadOnlyList<ImportBatchDto>>> ListBatchesAsync(
        ClaimsPrincipal actor, Guid institutionId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ImportOperationResult<ImportBatchDetailsDto>> GetBatchAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ImportOperationResult<ImportBatchDetailsDto>> ProcessBatchAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ImportOperationResult<ImportBatchDetailsDto>> RetryFailedAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ImportOperationResult<IReadOnlyList<ImportAttemptDto>>> ListAttemptsAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default);
    ImportContractCatalog GetContractCatalog();
}
