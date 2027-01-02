using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;

namespace Neg.Api.Imports;

public sealed partial class ImportService(
    NegDbContext database,
    IInstitutionAuthorizationService authorizationService,
    IHttpContextAccessor httpContextAccessor,
    IInstitutionTenantContext tenantContext,
    ILogger<ImportService> logger) : IImportService
{
    private const string CurrentSchemaVersion = "1.0";
    private const int MaximumRows = 5000;
    private const int MaximumPayloadBytes = 65_536;
    private const int MaximumBatchBytes = 16_777_216;
    private const int MaximumAttempts = 3;
    private static readonly string[] SupportedDomains =
        ["institution.reference", "academic.term", "course.catalog", "learner.enrollment"];

    public async Task<ImportOperationResult<ImportBatchDetailsDto>> CreateBatchAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        CreateImportBatchRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ImportBatchDetailsDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ImportBatchDetailsDto>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, null, request.Classification, "manage", correlationId, cancellationToken))
            return Failure<ImportBatchDetailsDto>(403, "import_management_forbidden");
        if (!ValidBatchRequest(request))
            return Failure<ImportBatchDetailsDto>(400, "invalid_import_batch");

        var sourceSystem = request.SourceSystem.Trim().ToLowerInvariant();
        var dataDomain = request.DataDomain.Trim().ToLowerInvariant();
        var idempotencyKey = request.IdempotencyKey.Trim();
        var requestHash = ComputeRequestHash(request);
        var existing = await database.ImportBatches.AsNoTracking().SingleOrDefaultAsync(batch =>
            batch.InstitutionId == institutionId
            && batch.SourceSystem == sourceSystem
            && batch.DataDomain == dataDomain
            && batch.IdempotencyKey == idempotencyKey, cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
                return Failure<ImportBatchDetailsDto>(409, "idempotency_key_reused_with_different_import");
            return Success(await GetDetailsAsync(existing, cancellationToken), 200);
        }

        var now = DateTimeOffset.UtcNow;
        var batch = new ImportBatch
        {
            Id = Guid.NewGuid(),
            InstitutionId = institutionId,
            SourceSystem = sourceSystem,
            DataDomain = dataDomain,
            SchemaVersion = request.SchemaVersion,
            Classification = request.Classification,
            Mode = request.Mode,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            Status = ImportBatchStatus.Ready,
            TotalRows = request.Records.Length,
            CreatedByUserId = actorId.Value,
            CorrelationId = Limit(correlationId, 64),
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        };
        database.ImportBatches.Add(batch);

        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var rowNumber = 0;
        foreach (var row in request.Records)
        {
            rowNumber++;
            var recordKey = row.RecordKey.Trim();
            var errors = new List<string>();
            if (!seenKeys.Add(recordKey)) errors.Add("duplicate_record_key_in_batch");
            var safePayload = HasSafeProperties(row.Payload);
            var schemaError = ValidatePayload(dataDomain, request.Classification, recordKey, row.Payload);
            if (schemaError is not null) errors.Add(schemaError);
            var canonicalPayloadJson = CanonicalJson(row.Payload);
            var payloadJson = safePayload && errors.Count == 0 ? canonicalPayloadJson : "{}";
            var payloadHash = Hash(canonicalPayloadJson);
            var record = new ImportRecord
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                InstitutionId = institutionId,
                RowNumber = rowNumber,
                RecordKey = recordKey,
                PayloadHash = payloadHash,
                PayloadJson = payloadJson,
                ValidationErrorsJson = JsonSerializer.Serialize(errors),
                Status = errors.Count == 0 ? ImportRecordStatus.Validated : ImportRecordStatus.Rejected,
                LastErrorCode = errors.FirstOrDefault(),
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            };
            database.ImportRecords.Add(record);
            if (errors.Count == 0) batch.ValidRows++;
            else batch.RejectedRows++;
        }

        batch.Status = batch.ValidRows == 0
            ? ImportBatchStatus.Rejected
            : batch.RejectedRows == 0
                ? ImportBatchStatus.Ready
                : ImportBatchStatus.PartiallyRejected;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<ImportBatchDetailsDto>(409, "import_batch_conflict");
        }
        return Success(await GetDetailsAsync(batch, cancellationToken), 201);
    }

    public async Task<ImportOperationResult<IReadOnlyList<ImportBatchDto>>> ListBatchesAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null)
            return Failure<IReadOnlyList<ImportBatchDto>>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<ImportBatchDto>>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, null, 1, "read", correlationId, cancellationToken))
            return Failure<IReadOnlyList<ImportBatchDto>>(403, "import_read_forbidden");

        var actorId = ActorId(actor)!.Value;
        var now = DateTimeOffset.UtcNow;
        var clearanceLevel = await database.InstitutionMemberships.AsNoTracking()
            .Where(membership => membership.UserId == actorId
                && membership.InstitutionId == institutionId
                && membership.Status == InstitutionMembershipStatus.Active
                && membership.ValidFrom <= now
                && (membership.ExpiresAt == null || membership.ExpiresAt > now))
            .Select(membership => membership.ClearanceLevel)
            .SingleOrDefaultAsync(cancellationToken);
        var batches = await database.ImportBatches.AsNoTracking()
            .Where(batch => batch.InstitutionId == institutionId && batch.Classification <= clearanceLevel)
            .OrderByDescending(batch => batch.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<ImportBatchDto>>(batches.Select(ToBatchDto).ToArray(), 200);
    }

    public async Task<ImportOperationResult<ImportBatchDetailsDto>> GetBatchAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid batchId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null) return Failure<ImportBatchDetailsDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ImportBatchDetailsDto>(404, "tenant_context_mismatch");
        var batch = await database.ImportBatches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == batchId && item.InstitutionId == institutionId, cancellationToken);
        if (batch is null) return Failure<ImportBatchDetailsDto>(404, "import_batch_not_found");
        if (!await IsAuthorizedAsync(actor, institutionId, batchId, batch.Classification, "read", correlationId, cancellationToken))
            return Failure<ImportBatchDetailsDto>(403, "import_read_forbidden");
        return Success(await GetDetailsAsync(batch, cancellationToken), 200);
    }

    public Task<ImportOperationResult<ImportBatchDetailsDto>> ProcessBatchAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default) =>
        ProcessRowsAsync(actor, institutionId, batchId, correlationId, retryOnly: false, cancellationToken);

    public Task<ImportOperationResult<ImportBatchDetailsDto>> RetryFailedAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid batchId, string? correlationId,
        CancellationToken cancellationToken = default) =>
        ProcessRowsAsync(actor, institutionId, batchId, correlationId, retryOnly: true, cancellationToken);

    public async Task<ImportOperationResult<IReadOnlyList<ImportAttemptDto>>> ListAttemptsAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid batchId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null)
            return Failure<IReadOnlyList<ImportAttemptDto>>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<ImportAttemptDto>>(404, "tenant_context_mismatch");
        var batch = await database.ImportBatches.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == batchId && item.InstitutionId == institutionId, cancellationToken);
        if (batch is null)
            return Failure<IReadOnlyList<ImportAttemptDto>>(404, "import_batch_not_found");
        if (!await IsAuthorizedAsync(actor, institutionId, batchId, batch.Classification, "read", correlationId, cancellationToken))
            return Failure<IReadOnlyList<ImportAttemptDto>>(403, "import_read_forbidden");

        var attempts = await database.ImportAttempts.AsNoTracking()
            .Where(attempt => attempt.BatchId == batchId && attempt.InstitutionId == institutionId)
            .OrderBy(attempt => attempt.StartedAt)
            .ThenBy(attempt => attempt.AttemptNumber)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<ImportAttemptDto>>(attempts.Select(ToAttemptDto).ToArray(), 200);
    }

    public ImportContractCatalog GetContractCatalog() => new(
        CurrentSchemaVersion,
        SupportedDomains,
        MaximumRows,
        MaximumPayloadBytes,
        MaximumBatchBytes,
        MaximumAttempts,
        ["CreateOnly", "Upsert"]);

    private async Task<ImportOperationResult<ImportBatchDetailsDto>> ProcessRowsAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid batchId,
        string? correlationId,
        bool retryOnly,
        CancellationToken cancellationToken)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ImportBatchDetailsDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ImportBatchDetailsDto>(404, "tenant_context_mismatch");
        var batch = await database.ImportBatches
            .SingleOrDefaultAsync(item => item.Id == batchId && item.InstitutionId == institutionId, cancellationToken);
        if (batch is null) return Failure<ImportBatchDetailsDto>(404, "import_batch_not_found");
        if (!await IsAuthorizedAsync(actor, institutionId, batchId, batch.Classification, "manage", correlationId, cancellationToken))
            return Failure<ImportBatchDetailsDto>(403, "import_management_forbidden");
        if (batch.Status == ImportBatchStatus.Completed && !retryOnly)
            return Success(await GetDetailsAsync(batch, cancellationToken), 200);
        if (batch.Status == ImportBatchStatus.Rejected)
            return Failure<ImportBatchDetailsDto>(409, "import_batch_has_no_valid_records");
        if (batch.Status == ImportBatchStatus.Processing)
            return Failure<ImportBatchDetailsDto>(409, "import_batch_not_processable");

        var eligible = await database.ImportRecords
            .Where(record => record.BatchId == batchId && record.InstitutionId == institutionId
                && (retryOnly ? record.Status == ImportRecordStatus.Failed : record.Status == ImportRecordStatus.Validated))
            .OrderBy(record => record.RowNumber)
            .ToListAsync(cancellationToken);
        if (eligible.Count == 0)
            return Failure<ImportBatchDetailsDto>(409, retryOnly ? "no_failed_records_to_retry" : "no_validated_records_to_process");
        if (retryOnly && eligible.All(record => record.AttemptCount >= MaximumAttempts))
            return Failure<ImportBatchDetailsDto>(409, "maximum_import_attempts_exceeded");

        var currentTransaction = database.Database.CurrentTransaction;
        var ownsTransaction = currentTransaction is null;
        var transaction = currentTransaction ?? await database.Database.BeginTransactionAsync(cancellationToken);
        const string savepointName = "neg_import_process";
        if (!ownsTransaction)
            await transaction.CreateSavepointAsync(savepointName, cancellationToken);
        try
        {
            batch.Status = ImportBatchStatus.Processing;
            batch.UpdatedAt = DateTimeOffset.UtcNow;
            batch.Version = Guid.NewGuid();
            var recordKeys = eligible.Select(record => record.RecordKey).Distinct(StringComparer.Ordinal).ToArray();
            var existingRecordRows = await database.ImportedRecords
                .Where(item => item.InstitutionId == institutionId
                    && item.DataDomain == batch.DataDomain
                    && recordKeys.Contains(item.RecordKey))
                .ToListAsync(cancellationToken);
            var existingRecords = existingRecordRows.ToDictionary(item => item.RecordKey, StringComparer.Ordinal);
            foreach (var record in eligible)
            {
                var startedAt = DateTimeOffset.UtcNow;
                var attemptNumber = record.AttemptCount + 1;
                if (attemptNumber > MaximumAttempts)
                {
                    record.Status = ImportRecordStatus.Failed;
                    record.LastErrorCode = "maximum_attempts_exceeded";
                    record.UpdatedAt = startedAt;
                    continue;
                }

                record.AttemptCount = attemptNumber;
                record.Status = ImportRecordStatus.Processing;
                record.LastErrorCode = null;
                existingRecords.TryGetValue(record.RecordKey, out var existing);

                ImportAttemptOutcome outcome;
                string? errorCode = null;
                string? message = null;
                if (existing is null)
                {
                    var importedRecord = new ImportedRecord
                    {
                        Id = Guid.NewGuid(),
                        InstitutionId = institutionId,
                        DataDomain = batch.DataDomain,
                        Classification = batch.Classification,
                        RecordKey = record.RecordKey,
                        PayloadHash = record.PayloadHash,
                        PayloadJson = record.PayloadJson,
                        SourceSystem = batch.SourceSystem,
                        LastBatchId = batch.Id,
                        ImportedAt = startedAt,
                        UpdatedAt = startedAt,
                        Version = Guid.NewGuid()
                    };
                    database.ImportedRecords.Add(importedRecord);
                    existingRecords.Add(record.RecordKey, importedRecord);
                    record.Status = ImportRecordStatus.Imported;
                    outcome = ImportAttemptOutcome.Imported;
                }
                else if (string.Equals(existing.PayloadHash, record.PayloadHash, StringComparison.Ordinal)
                    && batch.Classification > existing.Classification)
                {
                    existing.Classification = batch.Classification;
                    existing.LastBatchId = batch.Id;
                    existing.UpdatedAt = startedAt;
                    existing.Version = Guid.NewGuid();
                    record.Status = ImportRecordStatus.Updated;
                    outcome = ImportAttemptOutcome.Updated;
                }
                else if (string.Equals(existing.PayloadHash, record.PayloadHash, StringComparison.Ordinal))
                {
                    record.Status = ImportRecordStatus.Duplicate;
                    outcome = ImportAttemptOutcome.Duplicate;
                }
                else if (batch.Mode == ImportMode.CreateOnly)
                {
                    record.Status = ImportRecordStatus.Conflict;
                    record.LastErrorCode = "record_key_conflict";
                    errorCode = "record_key_conflict";
                    message = "The record key already exists with a different payload.";
                    outcome = ImportAttemptOutcome.Conflict;
                }
                else
                {
                    existing.Classification = Math.Max(existing.Classification, batch.Classification);
                    existing.PayloadHash = record.PayloadHash;
                    existing.PayloadJson = record.PayloadJson;
                    existing.SourceSystem = batch.SourceSystem;
                    existing.LastBatchId = batch.Id;
                    existing.UpdatedAt = startedAt;
                    existing.Version = Guid.NewGuid();
                    record.Status = ImportRecordStatus.Updated;
                    outcome = ImportAttemptOutcome.Updated;
                }

                record.ProcessedAt = startedAt;
                record.UpdatedAt = startedAt;
                record.Version = Guid.NewGuid();
                database.ImportAttempts.Add(new ImportAttempt
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    RecordId = record.Id,
                    InstitutionId = institutionId,
                    ActorUserId = actorId.Value,
                    AttemptNumber = attemptNumber,
                    Outcome = outcome,
                    ErrorCode = errorCode,
                    Message = message,
                    CorrelationId = Limit(correlationId, 64) ?? batch.CorrelationId,
                    StartedAt = startedAt,
                    CompletedAt = DateTimeOffset.UtcNow
                });
            }

            await database.SaveChangesAsync(cancellationToken);
            RecalculateBatch(batch, await database.ImportRecords
                .Where(record => record.BatchId == batch.Id && record.InstitutionId == institutionId)
                .ToListAsync(cancellationToken));
            batch.UpdatedAt = DateTimeOffset.UtcNow;
            batch.Version = Guid.NewGuid();
            await database.SaveChangesAsync(cancellationToken);
            if (ownsTransaction)
                await transaction.CommitAsync(cancellationToken);
            else
                await transaction.ReleaseSavepointAsync(savepointName, cancellationToken);
            return Success(await GetDetailsAsync(batch, cancellationToken), 200);
        }
        catch (DbUpdateException exception)
        {
            logger.LogError(
                "Import processing persistence failure for batch {BatchId} in institution {InstitutionId}. ExceptionType: {ExceptionType}",
                batchId,
                institutionId,
                exception.GetType().Name);
            if (ownsTransaction)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                await transaction.DisposeAsync();
                ownsTransaction = false;
            }
            else
            {
                await transaction.RollbackToSavepointAsync(savepointName, CancellationToken.None);
            }
            database.ChangeTracker.Clear();
            var failedBatch = await database.ImportBatches.SingleAsync(item =>
                item.Id == batchId && item.InstitutionId == institutionId, cancellationToken);
            if (failedBatch.Status == ImportBatchStatus.Completed)
                return Success(await GetDetailsAsync(failedBatch, cancellationToken), 200);
            var failedRecords = await database.ImportRecords
                .Where(record => record.BatchId == batchId && record.InstitutionId == institutionId
                    && (retryOnly ? record.Status == ImportRecordStatus.Failed : record.Status == ImportRecordStatus.Validated))
                .OrderBy(record => record.RowNumber)
                .ToListAsync(cancellationToken);
            if (failedRecords.Count == 0)
                return Success(await GetDetailsAsync(failedBatch, cancellationToken), 200);
            var failedAt = DateTimeOffset.UtcNow;
            foreach (var record in failedRecords)
            {
                if (record.AttemptCount >= MaximumAttempts) continue;
                var attemptNumber = ++record.AttemptCount;
                record.Status = ImportRecordStatus.Failed;
                record.LastErrorCode = "transient_persistence_failure";
                record.UpdatedAt = failedAt;
                record.Version = Guid.NewGuid();
                database.ImportAttempts.Add(new ImportAttempt
                {
                    Id = Guid.NewGuid(),
                    BatchId = batchId,
                    RecordId = record.Id,
                    InstitutionId = institutionId,
                    ActorUserId = actorId.Value,
                    AttemptNumber = attemptNumber,
                    Outcome = ImportAttemptOutcome.Failed,
                    ErrorCode = "transient_persistence_failure",
                    Message = "The import transaction failed; this row can be retried.",
                    CorrelationId = Limit(correlationId, 64) ?? failedBatch.CorrelationId,
                    StartedAt = failedAt,
                    CompletedAt = failedAt
                });
            }
            RecalculateBatch(failedBatch, await database.ImportRecords
                .Where(record => record.BatchId == batchId && record.InstitutionId == institutionId)
                .ToListAsync(cancellationToken));
            failedBatch.UpdatedAt = failedAt;
            failedBatch.Version = Guid.NewGuid();
            await database.SaveChangesAsync(cancellationToken);
            return Success(await GetDetailsAsync(failedBatch, cancellationToken), 503);
        }
        finally
        {
            if (ownsTransaction)
                await transaction.DisposeAsync();
        }
    }

    private async Task<ImportBatchDetailsDto> GetDetailsAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        var records = await database.ImportRecords.AsNoTracking()
            .Where(record => record.BatchId == batch.Id && record.InstitutionId == batch.InstitutionId)
            .OrderBy(record => record.RowNumber)
            .ToListAsync(cancellationToken);
        return new ImportBatchDetailsDto(ToBatchDto(batch),
            records.Select(ToRecordDto).ToArray());
    }

    private async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid? resourceId,
        int classification,
        string action,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        var decision = await authorizationService.EvaluateAsync(
            actor,
            new InstitutionAuthorizationResource(institutionId, resourceId, null, null, classification, correlationId),
            "imports",
            action,
            cancellationToken);
        return decision.Allowed;
    }

    private bool TenantMatches(ClaimsPrincipal principal, Guid institutionId)
    {
        if (httpContextAccessor.HttpContext is null) return true;
        var actorId = ActorId(principal);
        return actorId is not null && tenantContext.IsResolved
            && tenantContext.InstitutionId == institutionId && tenantContext.UserId == actorId;
    }

    private static bool ValidBatchRequest(CreateImportBatchRequest request) =>
        SourceSystemRegex().IsMatch(request.SourceSystem?.Trim().ToLowerInvariant() ?? string.Empty)
        && SupportedDomains.Contains(request.DataDomain?.Trim().ToLowerInvariant() ?? string.Empty, StringComparer.Ordinal)
        && request.SchemaVersion == CurrentSchemaVersion
        && request.Classification is >= 1 and <= 4
        && Enum.IsDefined(request.Mode)
        && IdempotencyRegex().IsMatch(request.IdempotencyKey?.Trim() ?? string.Empty)
        && request.Records is { Length: >= 1 and <= MaximumRows }
        && request.Records.All(row => row is not null
            && RecordKeyRegex().IsMatch(row.RecordKey?.Trim() ?? string.Empty)
            && row.Payload.ValueKind == JsonValueKind.Object
            && Encoding.UTF8.GetByteCount(row.Payload.GetRawText()) <= MaximumPayloadBytes)
        && request.Records.Sum(row => (long)Encoding.UTF8.GetByteCount(row.Payload.GetRawText())) <= MaximumBatchBytes
        && ClassificationAllowed(request.DataDomain?.Trim().ToLowerInvariant() ?? string.Empty, request.Classification);

    private static bool ClassificationAllowed(string domain, int classification) => domain switch
    {
        "institution.reference" or "academic.term" or "course.catalog" => classification is 1 or 2,
        "learner.enrollment" => classification is 3 or 4,
        _ => false
    };

    private static string? ValidatePayload(
        string domain, int classification, string recordKey, JsonElement payload)
    {
        if (!HasSafeProperties(payload)) return "payload_contains_secret_or_duplicate_property";
        switch (domain)
        {
            case "institution.reference":
                if (!HasOnlyProperties(payload, "externalReference", "code", "name", "status")
                    || !ReadString(payload, "externalReference", 1, 128, out var institutionRef)
                    || !ReadString(payload, "code", 2, 32, out var institutionCode)
                    || !ReadString(payload, "name", 2, 160, out _)
                    || !ReadString(payload, "status", 6, 16, out var institutionStatus)
                    || institutionRef != recordKey
                    || !CodeRegex().IsMatch(institutionCode)
                    || !ValidStatus(institutionStatus))
                    return "institution_reference_schema_invalid";
                return null;

            case "academic.term":
                if (!HasOnlyProperties(payload, "externalReference", "code", "name", "startDate", "endDate", "status")
                    || !ReadString(payload, "externalReference", 1, 128, out var termRef)
                    || !ReadString(payload, "code", 2, 32, out var termCode)
                    || !ReadString(payload, "name", 2, 160, out _)
                    || !ReadString(payload, "startDate", 10, 10, out var start)
                    || !ReadString(payload, "endDate", 10, 10, out var end)
                    || !ReadString(payload, "status", 6, 16, out var termStatus)
                    || termRef != recordKey
                    || !CodeRegex().IsMatch(termCode)
                    || !DateOnly.TryParseExact(start, "yyyy-MM-dd", out var startDate)
                    || !DateOnly.TryParseExact(end, "yyyy-MM-dd", out var endDate)
                    || endDate < startDate
                    || !ValidStatus(termStatus))
                    return "academic_term_schema_invalid";
                return null;

            case "course.catalog":
                if (!HasOnlyProperties(payload, "externalReference", "code", "name", "creditHours", "status")
                    || !ReadString(payload, "externalReference", 1, 128, out var courseRef)
                    || !ReadString(payload, "code", 2, 32, out var courseCode)
                    || !ReadString(payload, "name", 2, 160, out _)
                    || !payload.TryGetProperty("creditHours", out var creditHours)
                    || creditHours.ValueKind != JsonValueKind.Number
                    || !creditHours.TryGetInt32(out var hours)
                    || hours is < 1 or > 60
                    || !ReadString(payload, "status", 6, 16, out var courseStatus)
                    || courseRef != recordKey
                    || !CodeRegex().IsMatch(courseCode)
                    || !ValidStatus(courseStatus))
                    return "course_catalog_schema_invalid";
                return null;

            case "learner.enrollment":
                if (classification < 3
                    || !HasOnlyProperties(payload, "externalReference", "learnerReference", "termCode", "courseCode", "status")
                    || !ReadString(payload, "externalReference", 1, 128, out var enrollmentRef)
                    || !ReadString(payload, "learnerReference", 8, 64, out var learnerRef)
                    || !ReadString(payload, "termCode", 2, 32, out var enrollmentTerm)
                    || !ReadString(payload, "courseCode", 2, 32, out var enrollmentCourse)
                    || !ReadString(payload, "status", 6, 16, out var enrollmentStatus)
                    || enrollmentRef != recordKey
                    || !PseudonymousReferenceRegex().IsMatch(learnerRef)
                    || !CodeRegex().IsMatch(enrollmentTerm)
                    || !CodeRegex().IsMatch(enrollmentCourse)
                    || !ValidStatus(enrollmentStatus))
                    return "learner_enrollment_schema_invalid";
                return null;

            default:
                return "unsupported_import_domain";
        }
    }

    private static bool HasSafeProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            if (properties.Select(property => property.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != properties.Length)
                return false;
            foreach (var property in properties)
            {
                if (SensitivePropertyRegex().IsMatch(property.Name) || !HasSafeProperties(property.Value))
                    return false;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().All(HasSafeProperties);
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString() ?? string.Empty;
            if (CredentialLiteralRegex().IsMatch(value)) return false;
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.UserInfo))
                return false;
        }
        return true;
    }

    private static bool HasOnlyProperties(JsonElement payload, params string[] names)
    {
        var allowed = names.ToHashSet(StringComparer.Ordinal);
        var properties = payload.EnumerateObject().ToArray();
        return properties.Length == allowed.Count
            && properties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() == allowed.Count
            && properties.All(property => allowed.Contains(property.Name));
    }

    private static bool ReadString(JsonElement payload, string name, int minLength, int maxLength, out string value)
    {
        value = string.Empty;
        if (!payload.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
            return false;
        value = element.GetString()?.Trim() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(value) && value.Length >= minLength && value.Length <= maxLength;
    }

    private static bool ValidStatus(string status) => status is "active" or "inactive" or "archived";

    private static string CanonicalJson(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteCanonicalJson(writer, element);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonicalJson(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                    WriteCanonicalJson(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString()?.Trim());
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private static string ComputeRequestHash(CreateImportBatchRequest request)
    {
        var rows = request.Records
            .OrderBy(row => row.RecordKey, StringComparer.Ordinal)
            .Select(row => $"{row.RecordKey.Trim()}:{Hash(CanonicalJson(row.Payload))}");
        var canonical = string.Join("\n",
            request.SourceSystem.Trim().ToLowerInvariant(),
            request.DataDomain.Trim().ToLowerInvariant(),
            request.SchemaVersion,
            request.Classification.ToString(),
            ((int)request.Mode).ToString(),
            string.Join("|", rows));
        return Hash(canonical);
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static void RecalculateBatch(ImportBatch batch, IReadOnlyCollection<ImportRecord> records)
    {
        batch.ImportedRows = records.Count(record => record.Status == ImportRecordStatus.Imported);
        batch.DuplicateRows = records.Count(record => record.Status == ImportRecordStatus.Duplicate);
        batch.UpdatedRows = records.Count(record => record.Status == ImportRecordStatus.Updated);
        batch.ConflictRows = records.Count(record => record.Status == ImportRecordStatus.Conflict);
        batch.FailedRows = records.Count(record => record.Status == ImportRecordStatus.Failed);
        batch.RejectedRows = records.Count(record => record.Status == ImportRecordStatus.Rejected);
        var successes = batch.ImportedRows + batch.DuplicateRows + batch.UpdatedRows;
        var errors = batch.RejectedRows + batch.ConflictRows + batch.FailedRows;
        batch.Status = errors == 0 && successes == batch.TotalRows
            ? ImportBatchStatus.Completed
            : successes > 0
                ? ImportBatchStatus.PartiallyRejected
                : batch.FailedRows > 0 || batch.ConflictRows > 0
                    ? ImportBatchStatus.Failed
                    : ImportBatchStatus.Rejected;
    }

    private static ImportBatchDto ToBatchDto(ImportBatch batch) => new(
        batch.Id, batch.InstitutionId, batch.CreatedByUserId, batch.SourceSystem, batch.DataDomain, batch.SchemaVersion,
        batch.Classification, batch.Mode, batch.Status, batch.TotalRows, batch.ValidRows,
        batch.RejectedRows, batch.ImportedRows, batch.DuplicateRows, batch.UpdatedRows,
        batch.ConflictRows, batch.FailedRows, batch.IdempotencyKey, batch.RequestHash,
        batch.CorrelationId, batch.CreatedAt, batch.UpdatedAt);

    private static ImportRecordDto ToRecordDto(ImportRecord record)
    {
        using var errors = JsonDocument.Parse(record.ValidationErrorsJson);
        using var payload = JsonDocument.Parse(record.PayloadJson);
        return new ImportRecordDto(record.Id, record.RowNumber, record.RecordKey, record.Status,
            record.AttemptCount, record.LastErrorCode, errors.RootElement.Clone(), payload.RootElement.Clone(),
            record.ProcessedAt);
    }

    private static ImportAttemptDto ToAttemptDto(ImportAttempt attempt) => new(
        attempt.Id, attempt.RecordId, attempt.ActorUserId, attempt.AttemptNumber, attempt.Outcome,
        attempt.ErrorCode, attempt.Message, attempt.CorrelationId, attempt.StartedAt, attempt.CompletedAt);

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    private static Guid? ActorId(ClaimsPrincipal actor) =>
        actor.Identity?.IsAuthenticated == true
        && Guid.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static ImportOperationResult<T> Success<T>(T data, int statusCode) => new(statusCode, data);
    private static ImportOperationResult<T> Failure<T>(int statusCode, string errorCode) => new(statusCode, default, errorCode);

    [GeneratedRegex("^[a-z][a-z0-9._-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex SourceSystemRegex();

    [GeneratedRegex("^[A-Za-z0-9._:-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex RecordKeyRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();

    [GeneratedRegex("^PSEUDO-[A-Za-z0-9_-]{8,58}$", RegexOptions.CultureInvariant)]
    private static partial Regex PseudonymousReferenceRegex();

    [GeneratedRegex("^[A-Za-z0-9._-]{8,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdempotencyRegex();

    [GeneratedRegex("(?i)(password|secret|token|api[_-]?key|private[_-]?key|client[_-]?secret|credential)", RegexOptions.CultureInvariant)]
    private static partial Regex SensitivePropertyRegex();

    [GeneratedRegex("(?i)(password|secret|token|api[_-]?key|private[_-]?key|credential)\\s*[:=]", RegexOptions.CultureInvariant)]
    private static partial Regex CredentialLiteralRegex();
}
