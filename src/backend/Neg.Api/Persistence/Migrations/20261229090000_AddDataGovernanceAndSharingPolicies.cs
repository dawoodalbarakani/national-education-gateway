using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229090000_AddDataGovernanceAndSharingPolicies")]
public sealed class AddDataGovernanceAndSharingPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "InstitutionDataSharingPolicies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OwnerInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                RecipientInstitutionId = table.Column<Guid>(type: "uuid", nullable: true),
                Scope = table.Column<int>(type: "integer", nullable: false),
                DataDomain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Purpose = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                MaximumClassification = table.Column<int>(type: "integer", nullable: false),
                RetentionDays = table.Column<int>(type: "integer", nullable: false),
                MinimumAggregationGroupSize = table.Column<int>(type: "integer", nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RevokedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                RevocationReason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InstitutionDataSharingPolicies", x => x.Id);
                table.CheckConstraint("CK_InstitutionDataSharingPolicies_Retention",
                    "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
                table.CheckConstraint("CK_InstitutionDataSharingPolicies_Classification",
                    "\"MaximumClassification\" BETWEEN 1 AND 4");
                table.CheckConstraint("CK_InstitutionDataSharingPolicies_Scope",
                    "(\"Scope\" = 1 AND \"RecipientInstitutionId\" IS NOT NULL AND \"OwnerInstitutionId\" <> \"RecipientInstitutionId\") OR (\"Scope\" = 2 AND \"RecipientInstitutionId\" IS NULL AND \"MinimumAggregationGroupSize\" >= 10)");
                table.ForeignKey(
                    name: "FK_InstitutionDataSharingPolicies_EducationalInstitutions_OwnerInstitutionId",
                    column: x => x.OwnerInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_InstitutionDataSharingPolicies_EducationalInstitutions_RecipientInstitutionId",
                    column: x => x.RecipientInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DataSharingRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequesterInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                OwnerInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                RecipientInstitutionId = table.Column<Guid>(type: "uuid", nullable: true),
                Scope = table.Column<int>(type: "integer", nullable: false),
                DataDomain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Purpose = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                RequestedClassification = table.Column<int>(type: "integer", nullable: false),
                RequestedRetentionDays = table.Column<int>(type: "integer", nullable: false),
                AggregationGroupSize = table.Column<int>(type: "integer", nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                Reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DecisionReason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                PolicyId = table.Column<Guid>(type: "uuid", nullable: true),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataSharingRequests", x => x.Id);
                table.CheckConstraint("CK_DataSharingRequests_Retention",
                    "\"RequestedRetentionDays\" >= 1 AND \"RequestedRetentionDays\" <= 3650");
                table.CheckConstraint("CK_DataSharingRequests_Classification",
                    "\"RequestedClassification\" BETWEEN 1 AND 4");
                table.CheckConstraint("CK_DataSharingRequests_Scope",
                    "(\"Scope\" = 1 AND \"RecipientInstitutionId\" = \"RequesterInstitutionId\" AND \"OwnerInstitutionId\" <> \"RequesterInstitutionId\" AND \"AggregationGroupSize\" IS NULL) OR (\"Scope\" = 2 AND \"RecipientInstitutionId\" IS NULL AND \"OwnerInstitutionId\" = \"RequesterInstitutionId\" AND \"AggregationGroupSize\" >= 10)");
                table.ForeignKey(
                    name: "FK_DataSharingRequests_EducationalInstitutions_RequesterInstitutionId",
                    column: x => x.RequesterInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingRequests_EducationalInstitutions_OwnerInstitutionId",
                    column: x => x.OwnerInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingRequests_EducationalInstitutions_RecipientInstitutionId",
                    column: x => x.RecipientInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingRequests_InstitutionDataSharingPolicies_PolicyId",
                    column: x => x.PolicyId,
                    principalTable: "InstitutionDataSharingPolicies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DataSharingAuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: true),
                PolicyId = table.Column<Guid>(type: "uuid", nullable: true),
                OwnerInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                RecipientInstitutionId = table.Column<Guid>(type: "uuid", nullable: true),
                Scope = table.Column<int>(type: "integer", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataSharingAuditEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_DataSharingAuditEvents_EducationalInstitutions_OwnerInstitutionId",
                    column: x => x.OwnerInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingAuditEvents_EducationalInstitutions_RecipientInstitutionId",
                    column: x => x.RecipientInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingAuditEvents_DataSharingRequests_RequestId",
                    column: x => x.RequestId,
                    principalTable: "DataSharingRequests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DataSharingAuditEvents_InstitutionDataSharingPolicies_PolicyId",
                    column: x => x.PolicyId,
                    principalTable: "InstitutionDataSharingPolicies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_InstitutionDataSharingPolicies_RecipientInstitutionId",
            "InstitutionDataSharingPolicies", "RecipientInstitutionId");
        migrationBuilder.CreateIndex("IX_InstitutionDataSharingPolicies_OwnerInstitutionId_RecipientInstitutionId_DataDomain_Purpose_Status",
            "InstitutionDataSharingPolicies", new[] { "OwnerInstitutionId", "RecipientInstitutionId", "DataDomain", "Purpose", "Status" });
        migrationBuilder.CreateIndex("IX_DataSharingRequests_RequesterInstitutionId_Status_CreatedAt",
            "DataSharingRequests", new[] { "RequesterInstitutionId", "Status", "CreatedAt" });
        migrationBuilder.CreateIndex("IX_DataSharingRequests_OwnerInstitutionId_Status_CreatedAt",
            "DataSharingRequests", new[] { "OwnerInstitutionId", "Status", "CreatedAt" });
        migrationBuilder.CreateIndex("IX_DataSharingRequests_RecipientInstitutionId",
            "DataSharingRequests", "RecipientInstitutionId");
        migrationBuilder.CreateIndex("IX_DataSharingRequests_PolicyId",
            "DataSharingRequests", "PolicyId");
        migrationBuilder.CreateIndex("IX_DataSharingAuditEvents_OwnerInstitutionId_OccurredAt",
            "DataSharingAuditEvents", new[] { "OwnerInstitutionId", "OccurredAt" });
        migrationBuilder.CreateIndex("IX_DataSharingAuditEvents_RecipientInstitutionId_OccurredAt",
            "DataSharingAuditEvents", new[] { "RecipientInstitutionId", "OccurredAt" });
        migrationBuilder.CreateIndex("IX_DataSharingAuditEvents_RequestId",
            "DataSharingAuditEvents", "RequestId");
        migrationBuilder.CreateIndex("IX_DataSharingAuditEvents_PolicyId",
            "DataSharingAuditEvents", "PolicyId");

        migrationBuilder.Sql("""
            ALTER TABLE "InstitutionDataSharingPolicies" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionDataSharingPolicies" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "InstitutionDataSharingPolicies"
                USING ("OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "RecipientInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "DataSharingRequests" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "DataSharingRequests" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "DataSharingRequests"
                USING ("RequesterInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("RequesterInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "DataSharingAuditEvents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "DataSharingAuditEvents" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "DataSharingAuditEvents"
                FOR SELECT
                USING ("OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "RecipientInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "institution_tenant_insert" ON "DataSharingAuditEvents"
                FOR INSERT
                WITH CHECK ("OwnerInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "RecipientInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_insert" ON "DataSharingAuditEvents";
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "DataSharingAuditEvents";
            ALTER TABLE "DataSharingAuditEvents" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "DataSharingAuditEvents" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "DataSharingRequests";
            ALTER TABLE "DataSharingRequests" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "DataSharingRequests" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "InstitutionDataSharingPolicies";
            ALTER TABLE "InstitutionDataSharingPolicies" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionDataSharingPolicies" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.DropTable("DataSharingAuditEvents");
        migrationBuilder.DropTable("DataSharingRequests");
        migrationBuilder.DropTable("InstitutionDataSharingPolicies");
    }
}
