using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Identity;
using Neg.Api.Imports;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class ImportPipelineTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public ImportPipelineTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Import_pipeline_validates_deduplicates_upserts_and_honors_batch_idempotency()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IImportService>();

        var first = new CreateImportBatchRequest(
            "sis-alpha", "institution.reference", "1.0", 1, ImportMode.CreateOnly,
            "import-idempotency-0001",
            [
                Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Al-Nahda School","status":"active"}"""),
                Row("INST-002", """{"externalReference":"INST-002","code":"SCH-002","name":"Invalid School","status":"pending"}"""),
                Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Duplicate Row","status":"active"}""")
            ]);

        var created = await service.CreateBatchAsync(actor, seed.InstitutionId, first, "neg020-create");
        Assert.Equal(201, created.StatusCode);
        Assert.Equal(ImportBatchStatus.PartiallyRejected, created.Data!.Batch.Status);
        Assert.Equal(3, created.Data.Batch.TotalRows);
        Assert.Equal(1, created.Data.Batch.ValidRows);
        Assert.Equal(2, created.Data.Batch.RejectedRows);
        Assert.Equal(ImportRecordStatus.Validated, created.Data.Records[0].Status);
        Assert.Equal(ImportRecordStatus.Rejected, created.Data.Records[1].Status);
        Assert.Equal("duplicate_record_key_in_batch", created.Data.Records[2].LastErrorCode);

        var replay = await service.CreateBatchAsync(actor, seed.InstitutionId, first, "neg020-replay");
        Assert.Equal(200, replay.StatusCode);
        Assert.Equal(created.Data.Batch.Id, replay.Data!.Batch.Id);
        var reorderedReplay = new CreateImportBatchRequest(
            first.SourceSystem, first.DataDomain, first.SchemaVersion, first.Classification, first.Mode,
            first.IdempotencyKey,
            [
                Row("INST-001", """{"name":"Al-Nahda School","status":"active","code":"SCH-001","externalReference":"INST-001"}"""),
                first.Records[1],
                first.Records[2]
            ]);
        var canonicalReplay = await service.CreateBatchAsync(actor, seed.InstitutionId, reorderedReplay, "neg020-canonical-replay");
        Assert.Equal(200, canonicalReplay.StatusCode);
        Assert.Equal(created.Data.Batch.Id, canonicalReplay.Data!.Batch.Id);

        var changedPayload = new CreateImportBatchRequest(
            first.SourceSystem, first.DataDomain, first.SchemaVersion, first.Classification, first.Mode,
            first.IdempotencyKey,
            [
                Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Changed Name","status":"active"}"""),
                first.Records[1],
                first.Records[2]
            ]);
        var conflictingReplay = await service.CreateBatchAsync(actor, seed.InstitutionId, changedPayload, "neg020-conflict");
        Assert.Equal(409, conflictingReplay.StatusCode);

        var processed = await service.ProcessBatchAsync(actor, seed.InstitutionId, created.Data.Batch.Id, "neg020-process");
        Assert.Equal(200, processed.StatusCode);
        Assert.Equal(ImportBatchStatus.PartiallyRejected, processed.Data!.Batch.Status);
        Assert.Equal(1, processed.Data.Batch.ImportedRows);
        Assert.Equal(2, processed.Data.Batch.RejectedRows);
        Assert.Equal(ImportRecordStatus.Imported, processed.Data.Records[0].Status);

        var attempts = await service.ListAttemptsAsync(actor, seed.InstitutionId, created.Data.Batch.Id, "neg020-attempts");
        var firstAttempt = Assert.Single(attempts.Data!);
        Assert.Equal(ImportAttemptOutcome.Imported, firstAttempt.Outcome);
        Assert.Equal("neg020-process", firstAttempt.CorrelationId);
        Assert.Equal(seed.UserId, firstAttempt.ActorUserId);

        var duplicateBatch = await CreateBatchAsync(service, actor, seed.InstitutionId,
            "import-idempotency-0002", ImportMode.CreateOnly,
            Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Al-Nahda School","status":"active"}"""));
        var duplicateProcessed = await service.ProcessBatchAsync(actor, seed.InstitutionId, duplicateBatch.Data!.Batch.Id, "neg020-deduplicate");
        Assert.Equal(ImportBatchStatus.Completed, duplicateProcessed.Data!.Batch.Status);
        Assert.Equal(1, duplicateProcessed.Data.Batch.DuplicateRows);
        Assert.Equal(ImportRecordStatus.Duplicate, duplicateProcessed.Data.Records[0].Status);

        var conflictBatch = await CreateBatchAsync(service, actor, seed.InstitutionId,
            "import-idempotency-0003", ImportMode.CreateOnly,
            Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Changed School Name","status":"active"}"""));
        var conflictProcessed = await service.ProcessBatchAsync(actor, seed.InstitutionId, conflictBatch.Data!.Batch.Id, "neg020-record-conflict");
        Assert.Equal(ImportBatchStatus.Failed, conflictProcessed.Data!.Batch.Status);
        Assert.Equal(1, conflictProcessed.Data.Batch.ConflictRows);
        Assert.Equal("record_key_conflict", conflictProcessed.Data.Records[0].LastErrorCode);

        var upsertRequest = new CreateImportBatchRequest(
            "sis-alpha", "institution.reference", "1.0", 2, ImportMode.Upsert,
            "import-idempotency-0004",
            [Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Updated School Name","status":"active"}""")]);
        var upsertBatch = await service.CreateBatchAsync(actor, seed.InstitutionId, upsertRequest, "neg020-upsert-create");
        var upserted = await service.ProcessBatchAsync(actor, seed.InstitutionId, upsertBatch.Data!.Batch.Id, "neg020-upsert");
        Assert.Equal(ImportBatchStatus.Completed, upserted.Data!.Batch.Status);
        Assert.Equal(1, upserted.Data.Batch.UpdatedRows);
        Assert.Equal(ImportRecordStatus.Updated, upserted.Data.Records[0].Status);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var database = verifyScope.ServiceProvider.GetRequiredService<NegDbContext>();
        var imported = await database.ImportedRecords.SingleAsync(record =>
            record.InstitutionId == seed.InstitutionId
            && record.DataDomain == "institution.reference"
            && record.RecordKey == "INST-001");
        Assert.Contains("Updated School Name", imported.PayloadJson);
        Assert.Equal(2, imported.Classification);
        Assert.Equal(upsertBatch.Data.Batch.Id, imported.LastBatchId);

        var lowerClassificationBatch = await CreateBatchAsync(service, actor, seed.InstitutionId,
            "import-idempotency-0005", ImportMode.Upsert,
            Row("INST-001", """{"externalReference":"INST-001","code":"SCH-001","name":"Lower Classification Update","status":"active"}"""));
        var lowerClassificationUpdate = await service.ProcessBatchAsync(actor, seed.InstitutionId,
            lowerClassificationBatch.Data!.Batch.Id, "neg020-lower-classification");
        Assert.Equal(ImportBatchStatus.Completed, lowerClassificationUpdate.Data!.Batch.Status);
        await using (var classificationScope = _factory.Services.CreateAsyncScope())
        {
            var classificationDatabase = classificationScope.ServiceProvider.GetRequiredService<NegDbContext>();
            var protectedRecord = await classificationDatabase.ImportedRecords.SingleAsync(record =>
                record.InstitutionId == seed.InstitutionId
                && record.DataDomain == "institution.reference"
                && record.RecordKey == "INST-001");
            Assert.Equal(2, protectedRecord.Classification);
        }

        var learnerBatch = await service.CreateBatchAsync(actor, seed.InstitutionId,
            new CreateImportBatchRequest(
                "sis-alpha", "learner.enrollment", "1.0", 3, ImportMode.CreateOnly,
                "import-idempotency-0006",
                [Row("ENR-001", """{"externalReference":"ENR-001","learnerReference":"PSEUDO-ABCD1234","termCode":"TERM-01","courseCode":"COURSE-01","status":"active"}""")]),
            "neg020-learner-enrollment");
        Assert.Equal(ImportBatchStatus.Ready, learnerBatch.Data!.Batch.Status);
        var learnerProcessed = await service.ProcessBatchAsync(actor, seed.InstitutionId,
            learnerBatch.Data.Batch.Id, "neg020-learner-process");
        Assert.Equal(ImportBatchStatus.Completed, learnerProcessed.Data!.Batch.Status);

        var catalog = service.GetContractCatalog();
        Assert.Equal("1.0", catalog.CurrentSchemaVersion);
        Assert.Contains("learner.enrollment", catalog.SupportedDomains);
        Assert.Equal(5000, catalog.MaximumRowsPerBatch);
    }

    [Fact]
    public async Task Import_pipeline_retries_failed_rows_and_rejects_pii_or_unsupported_schemas()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IImportService>();

        var invalidSchema = new CreateImportBatchRequest(
            "sis-alpha", "institution.reference", "2.0", 1, ImportMode.CreateOnly,
            "import-idempotency-0010",
            [Row("INST-010", """{"externalReference":"INST-010","code":"SCH-010","name":"School","status":"active"}""")]);
        Assert.Equal(400, (await service.CreateBatchAsync(actor, seed.InstitutionId, invalidSchema, "neg020-schema")).StatusCode);
        await using (var auditScope = _factory.Services.CreateAsyncScope())
        {
            var auditDatabase = auditScope.ServiceProvider.GetRequiredService<NegDbContext>();
            Assert.True(await auditDatabase.AuthorizationDecisionAudits.AnyAsync(item =>
                item.CorrelationId == "neg020-schema" && item.Allowed));
        }

        var secretPayload = new CreateImportBatchRequest(
            "sis-alpha", "institution.reference", "1.0", 1, ImportMode.CreateOnly,
            "import-idempotency-0011",
            [Row("INST-011", """{"externalReference":"INST-011","code":"SCH-011","name":"School","status":"active","apiKey":"secret"}""")]);
        var rejectedSecret = await service.CreateBatchAsync(actor, seed.InstitutionId, secretPayload, "neg020-secret");
        Assert.Equal(ImportBatchStatus.Rejected, rejectedSecret.Data!.Batch.Status);
        Assert.Equal("payload_contains_secret_or_duplicate_property", rejectedSecret.Data.Records[0].LastErrorCode);
        Assert.Equal("{}", rejectedSecret.Data.Records[0].Payload.GetRawText());
        Assert.DoesNotContain("secret", rejectedSecret.Data.Records[0].Payload.GetRawText().ToLowerInvariant());

        var learnerPii = new CreateImportBatchRequest(
            "sis-alpha", "learner.enrollment", "1.0", 4, ImportMode.CreateOnly,
            "import-idempotency-0012",
            [Row("ENR-001", """{"externalReference":"ENR-001","learnerReference":"123456789","termCode":"TERM-01","courseCode":"COURSE-01","status":"active"}""")]);
        var rejectedLearner = await service.CreateBatchAsync(actor, seed.InstitutionId, learnerPii, "neg020-pii");
        Assert.Equal(ImportBatchStatus.Rejected, rejectedLearner.Data!.Batch.Status);
        Assert.Equal("learner_enrollment_schema_invalid", rejectedLearner.Data.Records[0].LastErrorCode);
        Assert.Equal("{}", rejectedLearner.Data.Records[0].Payload.GetRawText());

        var retryBatch = await CreateBatchAsync(service, actor, seed.InstitutionId,
            "import-idempotency-0013", ImportMode.CreateOnly,
            Row("INST-013", """{"externalReference":"INST-013","code":"SCH-013","name":"Retry School","status":"active"}"""));
        var retryRecordId = retryBatch.Data!.Records[0].Id;
        await using (var mutateScope = _factory.Services.CreateAsyncScope())
        {
            var database = mutateScope.ServiceProvider.GetRequiredService<NegDbContext>();
            var batch = await database.ImportBatches.SingleAsync(item => item.Id == retryBatch.Data.Batch.Id);
            var record = await database.ImportRecords.SingleAsync(item => item.Id == retryRecordId);
            batch.Status = ImportBatchStatus.Failed;
            record.Status = ImportRecordStatus.Failed;
            record.AttemptCount = 1;
            record.LastErrorCode = "transient_persistence_failure";
            database.ImportAttempts.Add(new ImportAttempt
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                RecordId = record.Id,
                InstitutionId = seed.InstitutionId,
                ActorUserId = seed.UserId,
                AttemptNumber = 1,
                Outcome = ImportAttemptOutcome.Failed,
                ErrorCode = "transient_persistence_failure",
                Message = "Simulated transient failure",
                CorrelationId = "neg020-retry-seed",
                StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
                CompletedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            });
            await database.SaveChangesAsync();
        }

        await using var retryServiceScope = _factory.Services.CreateAsyncScope();
        var retryService = retryServiceScope.ServiceProvider.GetRequiredService<IImportService>();
        var retried = await retryService.RetryFailedAsync(actor, seed.InstitutionId, retryBatch.Data.Batch.Id, "neg020-retry");
        Assert.Equal(200, retried.StatusCode);
        Assert.Equal(ImportBatchStatus.Completed, retried.Data!.Batch.Status);
        Assert.Equal(ImportRecordStatus.Imported, retried.Data.Records[0].Status);
        Assert.Equal(2, retried.Data.Records[0].AttemptCount);

        var retryAttempts = await retryService.ListAttemptsAsync(actor, seed.InstitutionId, retryBatch.Data.Batch.Id, "neg020-retry-attempts");
        Assert.Equal(2, retryAttempts.Data!.Count);
        Assert.Contains(retryAttempts.Data, attempt => attempt.Outcome == ImportAttemptOutcome.Failed);
        Assert.Contains(retryAttempts.Data, attempt => attempt.Outcome == ImportAttemptOutcome.Imported);

        var exhaustedBatch = await CreateBatchAsync(service, actor, seed.InstitutionId,
            "import-idempotency-0014", ImportMode.CreateOnly,
            Row("INST-014", """{"externalReference":"INST-014","code":"SCH-014","name":"Retry Exhausted School","status":"active"}"""));
        var exhaustedRecordId = exhaustedBatch.Data!.Records[0].Id;
        await using (var exhaustedScope = _factory.Services.CreateAsyncScope())
        {
            var database = exhaustedScope.ServiceProvider.GetRequiredService<NegDbContext>();
            var batch = await database.ImportBatches.SingleAsync(item => item.Id == exhaustedBatch.Data.Batch.Id);
            var record = await database.ImportRecords.SingleAsync(item => item.Id == exhaustedRecordId);
            batch.Status = ImportBatchStatus.Failed;
            record.Status = ImportRecordStatus.Failed;
            record.AttemptCount = 3;
            record.LastErrorCode = "transient_persistence_failure";
            for (var attemptNumber = 1; attemptNumber <= 3; attemptNumber++)
            {
                database.ImportAttempts.Add(new ImportAttempt
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    RecordId = record.Id,
                    InstitutionId = seed.InstitutionId,
                    ActorUserId = seed.UserId,
                    AttemptNumber = attemptNumber,
                    Outcome = ImportAttemptOutcome.Failed,
                    ErrorCode = "transient_persistence_failure",
                    Message = "Retry limit fixture",
                    StartedAt = DateTimeOffset.UtcNow.AddMinutes(-attemptNumber),
                    CompletedAt = DateTimeOffset.UtcNow.AddMinutes(-attemptNumber)
                });
            }
            await database.SaveChangesAsync();
        }
        await using var exhaustedRetryScope = _factory.Services.CreateAsyncScope();
        var exhaustedService = exhaustedRetryScope.ServiceProvider.GetRequiredService<IImportService>();
        var exhaustedRetry = await exhaustedService.RetryFailedAsync(actor, seed.InstitutionId,
            exhaustedBatch.Data.Batch.Id, "neg020-retry-exhausted");
        Assert.Equal(409, exhaustedRetry.StatusCode);
        Assert.Equal("maximum_import_attempts_exceeded", exhaustedRetry.ErrorCode);
    }

    [Fact]
    public async Task Import_pipeline_permissions_are_scoped_to_the_owning_institution()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IImportService>();
        var request = new CreateImportBatchRequest(
            "sis-alpha", "institution.reference", "1.0", 1, ImportMode.CreateOnly,
            "import-idempotency-0020",
            [Row("INST-020", """{"externalReference":"INST-020","code":"SCH-020","name":"School","status":"active"}""")]);
        var forbidden = await service.CreateBatchAsync(actor, Guid.NewGuid(), request, "neg020-cross-tenant");
        Assert.Equal(403, forbidden.StatusCode);
    }

    [Fact]
    public async Task Import_pipeline_filters_sensitive_batches_by_membership_clearance()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IImportService>();
        var sensitive = await service.CreateBatchAsync(actor, seed.InstitutionId,
            new CreateImportBatchRequest(
                "sis-alpha", "learner.enrollment", "1.0", 3, ImportMode.CreateOnly,
                "import-idempotency-0030",
                [Row("ENR-030", """{"externalReference":"ENR-030","learnerReference":"PSEUDO-ABCD1234","termCode":"TERM-01","courseCode":"COURSE-01","status":"active"}""")]),
            "neg020-sensitive-batch");
        Assert.Equal(201, sensitive.StatusCode);

        await using (var clearanceScope = _factory.Services.CreateAsyncScope())
        {
            var database = clearanceScope.ServiceProvider.GetRequiredService<NegDbContext>();
            var membership = await database.InstitutionMemberships.SingleAsync(item =>
                item.UserId == seed.UserId && item.InstitutionId == seed.InstitutionId);
            membership.ClearanceLevel = 2;
            await database.SaveChangesAsync();
        }

        var cannotCreateHigherClassification = await service.CreateBatchAsync(actor, seed.InstitutionId,
            new CreateImportBatchRequest(
                "sis-alpha", "learner.enrollment", "1.0", 3, ImportMode.CreateOnly,
                "import-idempotency-0031",
                [Row("ENR-031", """{"externalReference":"ENR-031","learnerReference":"PSEUDO-ABCD5678","termCode":"TERM-01","courseCode":"COURSE-01","status":"active"}""")]),
            "neg020-clearance-create");
        Assert.Equal(403, cannotCreateHigherClassification.StatusCode);

        var forbiddenDetails = await service.GetBatchAsync(actor, seed.InstitutionId,
            sensitive.Data!.Batch.Id, "neg020-sensitive-read");
        Assert.Equal(403, forbiddenDetails.StatusCode);
        var forbiddenAttempts = await service.ListAttemptsAsync(actor, seed.InstitutionId,
            sensitive.Data.Batch.Id, "neg020-sensitive-attempts");
        Assert.Equal(403, forbiddenAttempts.StatusCode);
        var forbiddenProcess = await service.ProcessBatchAsync(actor, seed.InstitutionId,
            sensitive.Data.Batch.Id, "neg020-sensitive-process");
        Assert.Equal(403, forbiddenProcess.StatusCode);

        var visibleBatches = await service.ListBatchesAsync(actor, seed.InstitutionId, "neg020-clearance-list");
        Assert.Equal(200, visibleBatches.StatusCode);
        Assert.DoesNotContain(visibleBatches.Data!, batch => batch.Id == sensitive.Data.Batch.Id);
    }

    private async Task<ImportOperationResult<ImportBatchDetailsDto>> CreateBatchAsync(
        IImportService service,
        ClaimsPrincipal actor,
        Guid institutionId,
        string idempotencyKey,
        ImportMode mode,
        params ImportRowRequest[] records) =>
        await service.CreateBatchAsync(actor, institutionId,
            new CreateImportBatchRequest("sis-alpha", "institution.reference", "1.0", 1,
                mode, idempotencyKey, records), "neg020-helper");

    private static ImportRowRequest Row(string key, string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return new ImportRowRequest(key, document.RootElement.Clone());
    }

    private async Task<SeedData> SeedInstitutionAdminAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var userId = Guid.NewGuid();
        var institutionId = Guid.NewGuid();
        var ministry = new MinistryAuthority
        {
            Id = Guid.NewGuid(), Code = $"MOE-{Guid.NewGuid():N}"[..16],
            Name = "Ministry of Education", Status = RegistryStatus.Active,
            ValidFrom = today, CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid()
        };
        var type = new EducationalInstitutionType
        {
            Id = Guid.NewGuid(), Key = $"SCHOOL_{Guid.NewGuid():N}"[..16],
            Name = "School", CreatedAt = now
        };
        database.MinistryAuthorities.Add(ministry);
        database.EducationalInstitutionTypes.Add(type);
        database.EducationalInstitutions.Add(new EducationalInstitution
        {
            Id = institutionId,
            Code = $"SCH-{Guid.NewGuid():N}"[..16],
            OfficialName = "Import Test Institution",
            DisplayName = "Import Test Institution",
            InstitutionTypeId = type.Id,
            MinistryAuthorityId = ministry.Id,
            OwnershipType = InstitutionOwnershipType.Public,
            OwnerName = "Ministry of Education",
            Status = RegistryStatus.Active,
            ValidFrom = today,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        });
        var userName = $"import-admin-{Guid.NewGuid():N}";
        database.Users.Add(new NegUser
        {
            Id = userId,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = null,
            CreatedAt = now
        });

        var membershipId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        database.InstitutionMemberships.Add(new InstitutionMembership
        {
            Id = membershipId,
            UserId = userId,
            InstitutionId = institutionId,
            Status = InstitutionMembershipStatus.Active,
            ClearanceLevel = 4,
            ValidFrom = now.AddMinutes(-1),
            CreatedAt = now,
            UpdatedAt = now
        });
        database.InstitutionRoles.Add(new InstitutionRole
        {
            Id = roleId,
            InstitutionId = institutionId,
            Key = "import-admin",
            Name = "Import Administrator",
            CreatedAt = now
        });
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = membershipId,
            RoleId = roleId,
            InstitutionId = institutionId
        });
        foreach (var permission in new[] { "imports:manage:any", "imports:read:any" })
        {
            database.RolePermissions.Add(new RolePermission
            {
                RoleId = roleId,
                InstitutionId = institutionId,
                Permission = permission
            });
        }
        await database.SaveChangesAsync();
        return new SeedData(userId, institutionId);
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString("D"))],
            authenticationType: "integration-test"));

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }

    private sealed record SeedData(Guid UserId, Guid InstitutionId);
}
