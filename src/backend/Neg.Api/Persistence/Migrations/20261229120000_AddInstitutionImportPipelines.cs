using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229120000_AddInstitutionImportPipelines")]
public sealed class AddInstitutionImportPipelines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ImportBatches",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceSystem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                DataDomain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                SchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Classification = table.Column<int>(type: "integer", nullable: false),
                Mode = table.Column<int>(type: "integer", nullable: false),
                IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                TotalRows = table.Column<int>(type: "integer", nullable: false),
                ValidRows = table.Column<int>(type: "integer", nullable: false),
                RejectedRows = table.Column<int>(type: "integer", nullable: false),
                ImportedRows = table.Column<int>(type: "integer", nullable: false),
                DuplicateRows = table.Column<int>(type: "integer", nullable: false),
                UpdatedRows = table.Column<int>(type: "integer", nullable: false),
                ConflictRows = table.Column<int>(type: "integer", nullable: false),
                FailedRows = table.Column<int>(type: "integer", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportBatches", x => x.Id);
                table.CheckConstraint("CK_ImportBatches_Classification", "\"Classification\" BETWEEN 1 AND 4");
                table.CheckConstraint("CK_ImportBatches_Mode", "\"Mode\" BETWEEN 1 AND 2");
                table.CheckConstraint("CK_ImportBatches_Status", "\"Status\" BETWEEN 1 AND 6");
                table.CheckConstraint("CK_ImportBatches_TotalRows", "\"TotalRows\" BETWEEN 1 AND 5000");
                table.ForeignKey(
                    name: "FK_ImportBatches_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ImportRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                RowNumber = table.Column<int>(type: "integer", nullable: false),
                RecordKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                ValidationErrorsJson = table.Column<string>(type: "jsonb", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                AttemptCount = table.Column<int>(type: "integer", nullable: false),
                LastErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportRecords", x => x.Id);
                table.CheckConstraint("CK_ImportRecords_AttemptCount", "\"AttemptCount\" BETWEEN 0 AND 3");
                table.CheckConstraint("CK_ImportRecords_RowNumber", "\"RowNumber\" BETWEEN 1 AND 5000");
                table.CheckConstraint("CK_ImportRecords_Status", "\"Status\" BETWEEN 1 AND 8");
                table.ForeignKey(
                    name: "FK_ImportRecords_ImportBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "ImportBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ImportRecords_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ImportedRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                DataDomain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Classification = table.Column<int>(type: "integer", nullable: false),
                RecordKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                SourceSystem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                LastBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportedRecords", x => x.Id);
                table.CheckConstraint("CK_ImportedRecords_Classification", "\"Classification\" BETWEEN 1 AND 4");
                table.ForeignKey(
                    name: "FK_ImportedRecords_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ImportedRecords_ImportBatches_LastBatchId",
                    column: x => x.LastBatchId,
                    principalTable: "ImportBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ImportAttempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                AttemptNumber = table.Column<int>(type: "integer", nullable: false),
                Outcome = table.Column<int>(type: "integer", nullable: false),
                ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Message = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImportAttempts", x => x.Id);
                table.CheckConstraint("CK_ImportAttempts_AttemptNumber", "\"AttemptNumber\" BETWEEN 1 AND 3");
                table.CheckConstraint("CK_ImportAttempts_Outcome", "\"Outcome\" BETWEEN 1 AND 5");
                table.ForeignKey(
                    name: "FK_ImportAttempts_ImportBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "ImportBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ImportAttempts_ImportRecords_RecordId",
                    column: x => x.RecordId,
                    principalTable: "ImportRecords",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ImportAttempts_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ImportBatches_InstitutionId_SourceSystem_DataDomain_IdempotencyKey",
            table: "ImportBatches",
            columns: new[] { "InstitutionId", "SourceSystem", "DataDomain", "IdempotencyKey" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ImportBatches_InstitutionId_CreatedAt",
            table: "ImportBatches",
            columns: new[] { "InstitutionId", "CreatedAt" });
        migrationBuilder.CreateIndex(
            name: "IX_ImportRecords_BatchId_RowNumber",
            table: "ImportRecords",
            columns: new[] { "BatchId", "RowNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ImportRecords_BatchId_Status",
            table: "ImportRecords",
            columns: new[] { "BatchId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_ImportRecords_InstitutionId",
            table: "ImportRecords",
            column: "InstitutionId");
        migrationBuilder.CreateIndex(
            name: "IX_ImportedRecords_InstitutionId_DataDomain_RecordKey",
            table: "ImportedRecords",
            columns: new[] { "InstitutionId", "DataDomain", "RecordKey" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ImportedRecords_LastBatchId",
            table: "ImportedRecords",
            column: "LastBatchId");
        migrationBuilder.CreateIndex(
            name: "IX_ImportAttempts_RecordId_AttemptNumber",
            table: "ImportAttempts",
            columns: new[] { "RecordId", "AttemptNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ImportAttempts_BatchId_StartedAt",
            table: "ImportAttempts",
            columns: new[] { "BatchId", "StartedAt" });
        migrationBuilder.CreateIndex(
            name: "IX_ImportAttempts_InstitutionId",
            table: "ImportAttempts",
            column: "InstitutionId");

        migrationBuilder.Sql("""
            ALTER TABLE "ImportBatches" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ImportBatches" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "import_tenant_select" ON "ImportBatches"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_insert" ON "ImportBatches"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_update" ON "ImportBatches"
                FOR UPDATE
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "ImportRecords" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ImportRecords" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "import_tenant_select" ON "ImportRecords"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_insert" ON "ImportRecords"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_update" ON "ImportRecords"
                FOR UPDATE
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "ImportedRecords" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ImportedRecords" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "import_tenant_select" ON "ImportedRecords"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_insert" ON "ImportedRecords"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_update" ON "ImportedRecords"
                FOR UPDATE
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "ImportAttempts" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ImportAttempts" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "import_tenant_select" ON "ImportAttempts"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "import_tenant_insert" ON "ImportAttempts"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "import_tenant_insert" ON "ImportAttempts";
            DROP POLICY IF EXISTS "import_tenant_select" ON "ImportAttempts";
            ALTER TABLE "ImportAttempts" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ImportAttempts" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "import_tenant_update" ON "ImportedRecords";
            DROP POLICY IF EXISTS "import_tenant_insert" ON "ImportedRecords";
            DROP POLICY IF EXISTS "import_tenant_select" ON "ImportedRecords";
            ALTER TABLE "ImportedRecords" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ImportedRecords" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "import_tenant_update" ON "ImportRecords";
            DROP POLICY IF EXISTS "import_tenant_insert" ON "ImportRecords";
            DROP POLICY IF EXISTS "import_tenant_select" ON "ImportRecords";
            ALTER TABLE "ImportRecords" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ImportRecords" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "import_tenant_update" ON "ImportBatches";
            DROP POLICY IF EXISTS "import_tenant_insert" ON "ImportBatches";
            DROP POLICY IF EXISTS "import_tenant_select" ON "ImportBatches";
            ALTER TABLE "ImportBatches" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ImportBatches" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.DropTable("ImportAttempts");
        migrationBuilder.DropTable("ImportedRecords");
        migrationBuilder.DropTable("ImportRecords");
        migrationBuilder.DropTable("ImportBatches");
    }
}
