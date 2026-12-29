namespace Neg.Api.Imports;

public enum ImportMode
{
    CreateOnly = 1,
    Upsert = 2
}

public enum ImportBatchStatus
{
    Ready = 1,
    PartiallyRejected = 2,
    Processing = 3,
    Completed = 4,
    Failed = 5,
    Rejected = 6
}

public enum ImportRecordStatus
{
    Validated = 1,
    Rejected = 2,
    Processing = 3,
    Imported = 4,
    Duplicate = 5,
    Updated = 6,
    Conflict = 7,
    Failed = 8
}

public enum ImportAttemptOutcome
{
    Imported = 1,
    Duplicate = 2,
    Updated = 3,
    Conflict = 4,
    Failed = 5
}

public sealed class ImportBatch
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public string SourceSystem { get; set; } = string.Empty;
    public string DataDomain { get; set; } = string.Empty;
    public string SchemaVersion { get; set; } = string.Empty;
    public int Classification { get; set; }
    public ImportMode Mode { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public ImportBatchStatus Status { get; set; }
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int RejectedRows { get; set; }
    public int ImportedRows { get; set; }
    public int DuplicateRows { get; set; }
    public int UpdatedRows { get; set; }
    public int ConflictRows { get; set; }
    public int FailedRows { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class ImportRecord
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid InstitutionId { get; set; }
    public int RowNumber { get; set; }
    public string RecordKey { get; set; } = string.Empty;
    public string PayloadHash { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string ValidationErrorsJson { get; set; } = "[]";
    public ImportRecordStatus Status { get; set; }
    public int AttemptCount { get; set; }
    public string? LastErrorCode { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class ImportedRecord
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public string DataDomain { get; set; } = string.Empty;
    public int Classification { get; set; }
    public string RecordKey { get; set; } = string.Empty;
    public string PayloadHash { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string SourceSystem { get; set; } = string.Empty;
    public Guid LastBatchId { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class ImportAttempt
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid RecordId { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid ActorUserId { get; set; }
    public int AttemptNumber { get; set; }
    public ImportAttemptOutcome Outcome { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
}
