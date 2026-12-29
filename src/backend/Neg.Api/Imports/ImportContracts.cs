using System.Text.Json;

namespace Neg.Api.Imports;

public sealed record ImportRowRequest(string RecordKey, JsonElement Payload);

public sealed record CreateImportBatchRequest(
    string SourceSystem,
    string DataDomain,
    string SchemaVersion,
    int Classification,
    ImportMode Mode,
    string IdempotencyKey,
    ImportRowRequest[] Records);

public sealed record ImportBatchDto(
    Guid Id,
    Guid InstitutionId,
    Guid CreatedByUserId,
    string SourceSystem,
    string DataDomain,
    string SchemaVersion,
    int Classification,
    ImportMode Mode,
    ImportBatchStatus Status,
    int TotalRows,
    int ValidRows,
    int RejectedRows,
    int ImportedRows,
    int DuplicateRows,
    int UpdatedRows,
    int ConflictRows,
    int FailedRows,
    string IdempotencyKey,
    string RequestHash,
    string? CorrelationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ImportRecordDto(
    Guid Id,
    int RowNumber,
    string RecordKey,
    ImportRecordStatus Status,
    int AttemptCount,
    string? LastErrorCode,
    JsonElement ValidationErrors,
    JsonElement Payload,
    DateTimeOffset? ProcessedAt);

public sealed record ImportAttemptDto(
    Guid Id,
    Guid RecordId,
    Guid ActorUserId,
    int AttemptNumber,
    ImportAttemptOutcome Outcome,
    string? ErrorCode,
    string? Message,
    string? CorrelationId,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt);

public sealed record ImportBatchDetailsDto(
    ImportBatchDto Batch,
    ImportRecordDto[] Records);

public sealed record ImportOperationResult<T>(int StatusCode, T? Data = default, string? ErrorCode = null);

public sealed record ImportContractCatalog(
    string CurrentSchemaVersion,
    string[] SupportedDomains,
    int MaximumRowsPerBatch,
    int MaximumPayloadBytes,
    int MaximumBatchBytes,
    int MaximumAttempts,
    string[] SupportedModes);
