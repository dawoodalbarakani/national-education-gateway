using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;
using Neg.Api.Federation;
using Neg.Api.Connectors;
using Neg.Api.Imports;
using Npgsql;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class InstitutionRowLevelSecurityTests : IClassFixture<NegApiFactory>
{
    private static readonly string[] TenantTables =
    [
        "InstitutionMemberships",
        "InstitutionMembershipLifecycleEvents",
        "InstitutionRoles",
        "MembershipRoles",
        "RolePermissions",
        "AuthorizationDecisionAudits",
        "InstitutionDataSharingPolicies",
        "DataSharingRequests",
        "DataSharingAuditEvents",
        "FederationExchangeRecords",
        "FederationExchangeAuditEvents",
        "IntegrationConnectors",
        "ConnectorHealthEvents",
        "ConnectorAuditEvents",
        "ImportBatches",
        "ImportRecords",
        "ImportedRecords",
        "ImportAttempts"
    ];

    private readonly NegApiFactory _factory;

    public InstitutionRowLevelSecurityTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Runtime_role_has_no_database_or_role_admin_privileges_or_privileged_role_memberships()
    {
        await EnsureDatabaseAsync();
        await ProvisionRuntimeRoleAsync();
        var connectionString = Environment.GetEnvironmentVariable("NEG_RLS_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var roleCommand = new NpgsqlCommand("""
            SELECT rolsuper, rolcreatedb, rolcreaterole, rolinherit, rolbypassrls
            FROM pg_roles WHERE rolname = current_user
            """, connection))
        await using (var reader = await roleCommand.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.False(reader.GetBoolean(0), "The runtime role must not be a superuser.");
            Assert.False(reader.GetBoolean(1), "The runtime role must not create databases.");
            Assert.False(reader.GetBoolean(2), "The runtime role must not create or alter roles.");
            Assert.False(reader.GetBoolean(3), "The runtime role must not inherit ambient role privileges.");
            Assert.False(reader.GetBoolean(4), "The runtime role must not bypass row-level security.");
        }

        await using (var membershipCommand = new NpgsqlCommand("""
            SELECT COUNT(*)
            FROM pg_roles privileged
            WHERE (privileged.rolsuper OR privileged.rolbypassrls)
              AND privileged.oid <> (SELECT oid FROM pg_roles WHERE rolname = current_user)
              AND pg_has_role(current_user, privileged.oid, 'MEMBER')
            """, connection))
        {
            Assert.True((long)(await membershipCommand.ExecuteScalarAsync())! == 0L,
                "The runtime role must not be able to SET ROLE to a superuser or BYPASSRLS role.");
        }

        await using (var schemaCommand = new NpgsqlCommand(
            "SELECT has_schema_privilege(current_user, 'public', 'CREATE')", connection))
        {
            Assert.False((bool)(await schemaCommand.ExecuteScalarAsync())!,
                "The runtime role must not create objects in the application schema.");
        }

        foreach (var table in TenantTables)
        {
            await using var ownerCommand = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM pg_class WHERE relnamespace = 'public'::regnamespace " +
                "AND relname = @table AND relowner = (SELECT oid FROM pg_roles WHERE rolname = current_user))",
                connection);
            ownerCommand.Parameters.AddWithValue("table", table);
            Assert.False((bool)(await ownerCommand.ExecuteScalarAsync())!,
                $"The runtime role must not own tenant table {table}.");
        }
    }

    [Fact]
    public async Task Runtime_role_is_forced_through_RLS_and_cannot_read_or_write_another_tenant()
    {
        await EnsureDatabaseAsync();
        await ProvisionRuntimeRoleAsync();
        var connectionString = Environment.GetEnvironmentVariable("NEG_RLS_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "NEG_RLS_TEST_DATABASE must point to a non-superuser, non-BYPASSRLS runtime role.");

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await SeedTenantRowsAsync(tenantA, tenantB, userId);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var roleCommand = new NpgsqlCommand(
            "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user", connection))
        {
            Assert.False((bool)(await roleCommand.ExecuteScalarAsync())!);
        }

        foreach (var table in TenantTables)
        {
            await using var policyCommand = new NpgsqlCommand(
                "SELECT relrowsecurity AND relforcerowsecurity FROM pg_class " +
                "WHERE relname = @table AND relnamespace = 'public'::regnamespace", connection);
            policyCommand.Parameters.AddWithValue("table", table);
            Assert.True((bool)(await policyCommand.ExecuteScalarAsync())!, $"{table} must ENABLE and FORCE RLS.");

            var selectPolicy = table.StartsWith("Federation", StringComparison.Ordinal)
                ? "federation_tenant_select"
                : table.StartsWith("Connector", StringComparison.Ordinal) || table == "IntegrationConnectors"
                    ? "connector_tenant_select"
                    : table.StartsWith("Import", StringComparison.Ordinal)
                        ? "import_tenant_select"
                        : "institution_tenant_isolation";
            await using var definitionCommand = new NpgsqlCommand(
                "SELECT COUNT(*) FROM pg_policies WHERE schemaname = 'public' " +
                "AND tablename = @table AND policyname = @policy", connection);
            definitionCommand.Parameters.AddWithValue("table", table);
            definitionCommand.Parameters.AddWithValue("policy", selectPolicy);
            Assert.Equal(1L, (long)(await definitionCommand.ExecuteScalarAsync())!);
            if (table is "DataSharingAuditEvents" or "FederationExchangeRecords" or "FederationExchangeAuditEvents"
                or "IntegrationConnectors" or "ConnectorHealthEvents" or "ConnectorAuditEvents"
                or "ImportBatches" or "ImportRecords" or "ImportedRecords" or "ImportAttempts")
            {
                var insertPolicy = table.StartsWith("Federation", StringComparison.Ordinal)
                    ? "federation_tenant_insert"
                    : table.StartsWith("Connector", StringComparison.Ordinal) || table == "IntegrationConnectors"
                        ? "connector_tenant_insert"
                        : table.StartsWith("Import", StringComparison.Ordinal)
                            ? "import_tenant_insert"
                            : "institution_tenant_insert";
                await using var insertPolicyCommand = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM pg_policies WHERE schemaname = 'public' " +
                    "AND tablename = @table AND policyname = @policy", connection);
                insertPolicyCommand.Parameters.AddWithValue("table", table);
                insertPolicyCommand.Parameters.AddWithValue("policy", insertPolicy);
                Assert.Equal(1L, (long)(await insertPolicyCommand.ExecuteScalarAsync())!);
            }
            if (table is "ImportBatches" or "ImportRecords" or "ImportedRecords")
            {
                await using var importUpdatePolicyCommand = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM pg_policies WHERE schemaname = 'public' " +
                    "AND tablename = @table AND policyname = 'import_tenant_update'", connection);
                importUpdatePolicyCommand.Parameters.AddWithValue("table", table);
                Assert.Equal(1L, (long)(await importUpdatePolicyCommand.ExecuteScalarAsync())!);
            }
            if (table == "IntegrationConnectors")
            {
                await using var updatePolicyCommand = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM pg_policies WHERE schemaname = 'public' " +
                    "AND tablename = @table AND policyname = 'connector_tenant_update'", connection);
                updatePolicyCommand.Parameters.AddWithValue("table", table);
                Assert.Equal(1L, (long)(await updatePolicyCommand.ExecuteScalarAsync())!);
            }

        }

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, transaction, tenantA);
            foreach (var table in TenantTables)
            {
                var count = await CountRowsAsync(connection, transaction, table);
                Assert.Equal(1L, count);
            }

            await using var crossTenant = new NpgsqlCommand(
                "SELECT COUNT(*) FROM \"InstitutionMemberships\" WHERE \"InstitutionId\" = @tenant",
                connection, transaction);
            crossTenant.Parameters.AddWithValue("tenant", tenantB);
            Assert.Equal(0L, (long)(await crossTenant.ExecuteScalarAsync())!);
            await transaction.CommitAsync();
        }

        await using (var secondTenantTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, secondTenantTransaction, tenantB);
            foreach (var table in TenantTables)
                Assert.Equal(1L, await CountRowsAsync(connection, secondTenantTransaction, table));
            await secondTenantTransaction.CommitAsync();
        }

        await using (var noTenantContext = new NpgsqlCommand(
            "SELECT COUNT(*) FROM \"InstitutionMemberships\"", connection))
        {
            Assert.Equal(0L, (long)(await noTenantContext.ExecuteScalarAsync())!);
        }

        await using (var auditMutationTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, auditMutationTransaction, tenantA);
            await using var mutateAudit = new NpgsqlCommand(
                "UPDATE \"DataSharingAuditEvents\" SET \"Reason\" = 'tampered' WHERE \"OwnerInstitutionId\" = @tenant",
                connection, auditMutationTransaction);
            mutateAudit.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateAudit.ExecuteNonQueryAsync());
            await auditMutationTransaction.CommitAsync();
        }

        await using (var federationRecordMutation = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, federationRecordMutation, tenantA);
            await using var mutateFederationRecord = new NpgsqlCommand(
                "UPDATE \"FederationExchangeRecords\" SET \"Purpose\" = 'tampered' WHERE \"SourceInstitutionId\" = @tenant",
                connection, federationRecordMutation);
            mutateFederationRecord.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateFederationRecord.ExecuteNonQueryAsync());
            await federationRecordMutation.CommitAsync();
        }

        await using (var federationAuditMutation = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, federationAuditMutation, tenantA);
            await using var mutateFederationAudit = new NpgsqlCommand(
                "UPDATE \"FederationExchangeAuditEvents\" SET \"ReasonCode\" = 'tampered' WHERE \"SourceInstitutionId\" = @tenant",
                connection, federationAuditMutation);
            mutateFederationAudit.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateFederationAudit.ExecuteNonQueryAsync());
            await federationAuditMutation.CommitAsync();
        }

        await using (var connectorDeleteTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, connectorDeleteTransaction, tenantA);
            await using var deleteConnector = new NpgsqlCommand(
                "DELETE FROM \"IntegrationConnectors\" WHERE \"InstitutionId\" = @tenant",
                connection, connectorDeleteTransaction);
            deleteConnector.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await deleteConnector.ExecuteNonQueryAsync());
            await using var mutateConnectorHealth = new NpgsqlCommand(
                "UPDATE \"ConnectorHealthEvents\" SET \"Details\" = 'tampered' WHERE \"InstitutionId\" = @tenant",
                connection, connectorDeleteTransaction);
            mutateConnectorHealth.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateConnectorHealth.ExecuteNonQueryAsync());
            await using var mutateConnectorAudit = new NpgsqlCommand(
                "UPDATE \"ConnectorAuditEvents\" SET \"ReasonCode\" = 'tampered' WHERE \"InstitutionId\" = @tenant",
                connection, connectorDeleteTransaction);
            mutateConnectorAudit.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateConnectorAudit.ExecuteNonQueryAsync());
            await connectorDeleteTransaction.CommitAsync();
        }

        await using (var importImmutabilityTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, importImmutabilityTransaction, tenantA);
            await using var deleteImportBatch = new NpgsqlCommand(
                "DELETE FROM \"ImportBatches\" WHERE \"InstitutionId\" = @tenant",
                connection, importImmutabilityTransaction);
            deleteImportBatch.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await deleteImportBatch.ExecuteNonQueryAsync());
            await using var deleteImportRecords = new NpgsqlCommand(
                "DELETE FROM \"ImportRecords\" WHERE \"InstitutionId\" = @tenant",
                connection, importImmutabilityTransaction);
            deleteImportRecords.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await deleteImportRecords.ExecuteNonQueryAsync());
            await using var deleteImportedRecords = new NpgsqlCommand(
                "DELETE FROM \"ImportedRecords\" WHERE \"InstitutionId\" = @tenant",
                connection, importImmutabilityTransaction);
            deleteImportedRecords.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await deleteImportedRecords.ExecuteNonQueryAsync());
            await using var mutateImportAttempt = new NpgsqlCommand(
                "UPDATE \"ImportAttempts\" SET \"Message\" = 'tampered' WHERE \"InstitutionId\" = @tenant",
                connection, importImmutabilityTransaction);
            mutateImportAttempt.Parameters.AddWithValue("tenant", tenantA);
            Assert.Equal(0, await mutateImportAttempt.ExecuteNonQueryAsync());
            await using var updateOtherTenantImport = new NpgsqlCommand(
                "UPDATE \"ImportedRecords\" SET \"RecordKey\" = 'TAMPERED' WHERE \"InstitutionId\" = @other",
                connection, importImmutabilityTransaction);
            updateOtherTenantImport.Parameters.AddWithValue("other", tenantB);
            Assert.Equal(0, await updateOtherTenantImport.ExecuteNonQueryAsync());
            await importImmutabilityTransaction.CommitAsync();
        }

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, transaction, tenantA);
            await using var writeOtherTenant = new NpgsqlCommand(
                "INSERT INTO \"InstitutionRoles\" (\"Id\", \"InstitutionId\", \"Key\", \"Name\", \"IsSystemRole\", \"CreatedAt\") " +
                "VALUES (@id, @tenant, 'forbidden-cross-tenant', 'Forbidden', FALSE, now())",
                connection, transaction);
            writeOtherTenant.Parameters.AddWithValue("id", Guid.NewGuid());
            writeOtherTenant.Parameters.AddWithValue("tenant", tenantB);
            var exception = await Assert.ThrowsAsync<PostgresException>(() => writeOtherTenant.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
            await transaction.RollbackAsync();
        }
    }

    private async Task SeedTenantRowsAsync(Guid tenantA, Guid tenantB, Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = new NegUser
        {
            Id = userId,
            UserName = $"rls-user-{Guid.NewGuid():N}",
            NormalizedUserName = $"RLS-USER-{Guid.NewGuid():N}",
            CreatedAt = now
        };
        database.Users.Add(user);

        foreach (var tenantId in new[] { tenantA, tenantB })
        {
            var ministry = new MinistryAuthority
            {
                Id = Guid.NewGuid(), Code = $"MOE-{Guid.NewGuid():N}"[..16],
                Name = "Ministry of Education", Status = RegistryStatus.Active,
                ValidFrom = DateOnly.FromDateTime(now.UtcDateTime), CreatedAt = now,
                UpdatedAt = now, Version = Guid.NewGuid()
            };
            var institutionType = new EducationalInstitutionType
            {
                Id = Guid.NewGuid(), Key = $"SCHOOL_{Guid.NewGuid():N}"[..16],
                Name = "School", CreatedAt = now
            };
            database.MinistryAuthorities.Add(ministry);
            database.EducationalInstitutionTypes.Add(institutionType);
            database.EducationalInstitutions.Add(new EducationalInstitution
            {
                Id = tenantId,
                Code = $"SCH-{Guid.NewGuid():N}"[..16],
                OfficialName = "RLS Test Institution",
                DisplayName = "RLS Institution",
                InstitutionTypeId = institutionType.Id,
                MinistryAuthorityId = ministry.Id,
                OwnershipType = InstitutionOwnershipType.Public,
                OwnerName = "Ministry of Education",
                Status = RegistryStatus.Active,
                ValidFrom = DateOnly.FromDateTime(now.UtcDateTime),
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            });
            var membershipId = Guid.NewGuid();
            var roleId = Guid.NewGuid();
            database.InstitutionMemberships.Add(new InstitutionMembership
            {
                Id = membershipId,
                UserId = userId,
                InstitutionId = tenantId,
                Status = InstitutionMembershipStatus.Active,
                ClearanceLevel = 2,
                ValidFrom = now.AddMinutes(-1),
                CreatedAt = now,
                UpdatedAt = now
            });
            database.InstitutionMembershipLifecycleEvents.Add(new InstitutionMembershipLifecycleEvent
            {
                Id = Guid.NewGuid(),
                MembershipId = membershipId,
                InstitutionId = tenantId,
                ActorUserId = userId,
                NewStatus = InstitutionMembershipStatus.Active,
                EventType = "created",
                ReasonCode = "rls_test",
                OccurredAt = now
            });
            database.InstitutionRoles.Add(new InstitutionRole
            {
                Id = roleId,
                InstitutionId = tenantId,
                Key = "rls-test-role",
                Name = "RLS Test Role",
                CreatedAt = now
            });
            database.MembershipRoles.Add(new MembershipRole
            {
                MembershipId = membershipId,
                RoleId = roleId,
                InstitutionId = tenantId
            });
            database.RolePermissions.Add(new RolePermission
            {
                RoleId = roleId,
                InstitutionId = tenantId,
                Permission = "documents:read:any"
            });
            database.AuthorizationDecisionAudits.Add(new AuthorizationDecisionAudit
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                InstitutionId = tenantId,
                ResourceType = "documents",
                Action = "read",
                Allowed = true,
                ReasonCode = "rls_test",
                EvaluatedAt = now
            });
        }

        var sharingPolicyId = Guid.NewGuid();
        var sharingRequestId = Guid.NewGuid();
        database.InstitutionDataSharingPolicies.Add(new InstitutionDataSharingPolicy
        {
            Id = sharingPolicyId,
            OwnerInstitutionId = tenantA,
            RecipientInstitutionId = tenantB,
            Scope = DataSharingScope.InstitutionToInstitution,
            DataDomain = "student.enrollment",
            Purpose = "student-transfer",
            MaximumClassification = DataClassification.Confidential,
            RetentionDays = 30,
            Status = DataSharingPolicyStatus.Active,
            ValidFrom = DateOnly.FromDateTime(now.UtcDateTime),
            ApprovedByUserId = userId,
            ApprovedAt = now,
            CreatedAt = now,
            Version = Guid.NewGuid()
        });
        database.DataSharingRequests.Add(new DataSharingRequest
        {
            Id = sharingRequestId,
            RequesterInstitutionId = tenantB,
            OwnerInstitutionId = tenantA,
            RecipientInstitutionId = tenantB,
            Scope = DataSharingScope.InstitutionToInstitution,
            DataDomain = "student.enrollment",
            Purpose = "student-transfer",
            RequestedClassification = DataClassification.Confidential,
            RequestedRetentionDays = 30,
            Status = DataSharingRequestStatus.Approved,
            Reason = "RLS test sharing approval",
            RequestedByUserId = userId,
            CreatedAt = now,
            UpdatedAt = now,
            ReviewedByUserId = userId,
            ReviewedAt = now,
            PolicyId = sharingPolicyId,
            Version = Guid.NewGuid()
        });
        var federationPartnerId = Guid.NewGuid();
        var federationExchangeId = Guid.NewGuid();
        database.FederationPartners.Add(new FederationPartner
        {
            Id = federationPartnerId,
            InstitutionId = tenantB,
            PartnerCode = "RLS-FEDERATION",
            DisplayName = "RLS Federation Test Partner",
            ClientId = "neg_rls_test_client",
            ClientSecretHash = "test-hash-not-used-for-authentication",
            AllowedScopes = "exchange:submit exchange:read",
            Status = FederationPartnerStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        });
        database.FederationExchangeRecords.Add(new FederationExchangeRecord
        {
            Id = federationExchangeId,
            PartnerId = federationPartnerId,
            PolicyId = sharingPolicyId,
            SourceInstitutionId = tenantA,
            DestinationInstitutionId = tenantB,
            ContractVersion = "1.0",
            PayloadSchemaVersion = "1.0",
            DataDomain = "student.transfer",
            Purpose = "student-transfer",
            Classification = (int)DataClassification.Restricted,
            RetentionDays = 30,
            IdempotencyKey = "rls-test-idempotency-001",
            PayloadHash = new string('A', 64),
            PayloadJson = "{\"studentReference\":\"PSEUDO1234\",\"sendingInstitutionCode\":\"SRC001\",\"receivingInstitutionCode\":\"DST001\",\"transferEffectiveDate\":\"2026-12-29\"}",
            Status = FederationExchangeStatus.Accepted,
            ReceivedAt = now,
            CorrelationId = "rls-test-correlation"
        });
        database.FederationExchangeAuditEvents.Add(new FederationExchangeAuditEvent
        {
            Id = Guid.NewGuid(),
            ExchangeId = federationExchangeId,
            PartnerId = federationPartnerId,
            SourceInstitutionId = tenantA,
            DestinationInstitutionId = tenantB,
            Action = "accepted",
            ReasonCode = "rls_test",
            OccurredAt = now
        });

        database.DataSharingAuditEvents.Add(new DataSharingAuditEvent
        {
            Id = Guid.NewGuid(),
            RequestId = sharingRequestId,
            PolicyId = sharingPolicyId,
            OwnerInstitutionId = tenantA,
            RecipientInstitutionId = tenantB,
            Scope = DataSharingScope.InstitutionToInstitution,
            ActorUserId = userId,
            Action = "approved",
            ReasonCode = "rls_test",
            OccurredAt = now
        });

        foreach (var tenantId in new[] { tenantA, tenantB })
        {
            var connectorId = Guid.NewGuid();
            database.IntegrationConnectors.Add(new IntegrationConnector
            {
                Id = connectorId,
                InstitutionId = tenantId,
                Key = "RLS_CONNECTOR",
                DisplayName = "RLS Connector",
                Type = ConnectorType.StudentInformationSystem,
                Provider = "test-adapter",
                ContractVersion = "1.0",
                ProviderVersion = "1.0.0",
                ConfigurationJson = "{}",
                Status = ConnectorStatus.Configured,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            });
            database.ConnectorHealthEvents.Add(new ConnectorHealthEvent
            {
                Id = Guid.NewGuid(),
                ConnectorId = connectorId,
                InstitutionId = tenantId,
                Status = ConnectorHealthStatus.Healthy,
                LatencyMs = 42,
                ReasonCode = "rls_test",
                CheckedByUserId = userId,
                CheckedAt = now
            });
            database.ConnectorAuditEvents.Add(new ConnectorAuditEvent
            {
                Id = Guid.NewGuid(),
                ConnectorId = connectorId,
                InstitutionId = tenantId,
                ActorUserId = userId,
                Action = "created",
                ReasonCode = "rls_test",
                OccurredAt = now
            });
        }

        foreach (var tenantId in new[] { tenantA, tenantB })
        {
            var batchId = Guid.NewGuid();
            var recordId = Guid.NewGuid();
            var importNow = DateTimeOffset.UtcNow;
            const string payload = "{\"externalReference\":\"RLS-KEY\",\"code\":\"RLS-KEY\",\"name\":\"RLS Import Record\",\"status\":\"active\"}";
            database.ImportBatches.Add(new ImportBatch
            {
                Id = batchId,
                InstitutionId = tenantId,
                SourceSystem = "rls-test",
                DataDomain = "institution.reference",
                SchemaVersion = "1.0",
                Classification = 1,
                Mode = ImportMode.CreateOnly,
                IdempotencyKey = $"rls-import-{tenantId:N}",
                RequestHash = new string('A', 64),
                Status = ImportBatchStatus.Completed,
                TotalRows = 1,
                ValidRows = 1,
                ImportedRows = 1,
                CreatedByUserId = userId,
                CreatedAt = importNow,
                UpdatedAt = importNow,
                Version = Guid.NewGuid()
            });
            database.ImportRecords.Add(new ImportRecord
            {
                Id = recordId,
                BatchId = batchId,
                InstitutionId = tenantId,
                RowNumber = 1,
                RecordKey = "RLS-KEY",
                PayloadHash = new string('B', 64),
                PayloadJson = payload,
                ValidationErrorsJson = "[]",
                Status = ImportRecordStatus.Imported,
                AttemptCount = 1,
                ProcessedAt = importNow,
                CreatedAt = importNow,
                UpdatedAt = importNow,
                Version = Guid.NewGuid()
            });
            database.ImportedRecords.Add(new ImportedRecord
            {
                Id = Guid.NewGuid(),
                InstitutionId = tenantId,
                DataDomain = "institution.reference",
                Classification = 1,
                RecordKey = "RLS-KEY",
                PayloadHash = new string('B', 64),
                PayloadJson = payload,
                SourceSystem = "rls-test",
                LastBatchId = batchId,
                ImportedAt = importNow,
                UpdatedAt = importNow,
                Version = Guid.NewGuid()
            });
            database.ImportAttempts.Add(new ImportAttempt
            {
                Id = Guid.NewGuid(),
                BatchId = batchId,
                RecordId = recordId,
                InstitutionId = tenantId,
                ActorUserId = userId,
                AttemptNumber = 1,
                Outcome = ImportAttemptOutcome.Imported,
                CorrelationId = "rls-test",
                StartedAt = importNow,
                CompletedAt = importNow
            });
        }

        await database.SaveChangesAsync();
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('neg.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await command.ExecuteScalarAsync();
    }

    private static async Task<long> CountRowsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string table)
    {
        await using var command = new NpgsqlCommand($"SELECT COUNT(*) FROM \"{table}\"", connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task ProvisionRuntimeRoleAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.ExecuteSqlRawAsync("""
            DO $neg$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'neg_runtime') THEN
                    CREATE ROLE neg_runtime LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                ELSE
                    ALTER ROLE neg_runtime WITH LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                END IF;
            END
            $neg$;
            GRANT CONNECT ON DATABASE neg_test TO neg_runtime;
            GRANT USAGE ON SCHEMA public TO neg_runtime;
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO neg_runtime;
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO neg_runtime;
            """);
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }
}
