using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229100000_AddFederationHubAndContracts")]
public sealed class AddFederationHubAndContracts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FederationPartners",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                PartnerCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                ClientId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ClientSecretHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                AllowedScopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FederationPartners", x => x.Id);
                table.ForeignKey(
                    name: "FK_FederationPartners_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FederationAccessTokens",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PartnerId = table.Column<Guid>(type: "uuid", nullable: false),
                TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Scopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FederationAccessTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_FederationAccessTokens_FederationPartners_PartnerId",
                    column: x => x.PartnerId,
                    principalTable: "FederationPartners",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FederationExchangeRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PartnerId = table.Column<Guid>(type: "uuid", nullable: false),
                PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                DestinationInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                ContractVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                PayloadSchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                DataDomain = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Purpose = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Classification = table.Column<int>(type: "integer", nullable: false),
                RetentionDays = table.Column<int>(type: "integer", nullable: false),
                IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FederationExchangeRecords", x => x.Id);
                table.CheckConstraint("CK_FederationExchangeRecords_Retention",
                    "\"RetentionDays\" >= 1 AND \"RetentionDays\" <= 3650");
                table.CheckConstraint("CK_FederationExchangeRecords_Classification",
                    "\"Classification\" BETWEEN 1 AND 4");
                table.ForeignKey(
                    name: "FK_FederationExchangeRecords_FederationPartners_PartnerId",
                    column: x => x.PartnerId,
                    principalTable: "FederationPartners",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeRecords_InstitutionDataSharingPolicies_PolicyId",
                    column: x => x.PolicyId,
                    principalTable: "InstitutionDataSharingPolicies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeRecords_EducationalInstitutions_SourceInstitutionId",
                    column: x => x.SourceInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeRecords_EducationalInstitutions_DestinationInstitutionId",
                    column: x => x.DestinationInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FederationExchangeAuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ExchangeId = table.Column<Guid>(type: "uuid", nullable: true),
                PartnerId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                DestinationInstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FederationExchangeAuditEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_FederationExchangeAuditEvents_FederationExchangeRecords_ExchangeId",
                    column: x => x.ExchangeId,
                    principalTable: "FederationExchangeRecords",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeAuditEvents_FederationPartners_PartnerId",
                    column: x => x.PartnerId,
                    principalTable: "FederationPartners",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeAuditEvents_EducationalInstitutions_SourceInstitutionId",
                    column: x => x.SourceInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FederationExchangeAuditEvents_EducationalInstitutions_DestinationInstitutionId",
                    column: x => x.DestinationInstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_FederationPartners_InstitutionId", "FederationPartners", "InstitutionId");
        migrationBuilder.CreateIndex("IX_FederationPartners_PartnerCode", "FederationPartners", "PartnerCode", unique: true);
        migrationBuilder.CreateIndex("IX_FederationPartners_ClientId", "FederationPartners", "ClientId", unique: true);
        migrationBuilder.CreateIndex("IX_FederationAccessTokens_PartnerId_ExpiresAt", "FederationAccessTokens", new[] { "PartnerId", "ExpiresAt" });
        migrationBuilder.CreateIndex("IX_FederationAccessTokens_TokenHash", "FederationAccessTokens", "TokenHash", unique: true);
        migrationBuilder.CreateIndex("IX_FederationExchangeRecords_PartnerId_IdempotencyKey", "FederationExchangeRecords", new[] { "PartnerId", "IdempotencyKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_FederationExchangeRecords_PolicyId", "FederationExchangeRecords", "PolicyId");
        migrationBuilder.CreateIndex("IX_FederationExchangeRecords_SourceInstitutionId_ReceivedAt", "FederationExchangeRecords", new[] { "SourceInstitutionId", "ReceivedAt" });
        migrationBuilder.CreateIndex("IX_FederationExchangeRecords_DestinationInstitutionId_ReceivedAt", "FederationExchangeRecords", new[] { "DestinationInstitutionId", "ReceivedAt" });
        migrationBuilder.CreateIndex("IX_FederationExchangeAuditEvents_ExchangeId", "FederationExchangeAuditEvents", "ExchangeId");
        migrationBuilder.CreateIndex("IX_FederationExchangeAuditEvents_PartnerId", "FederationExchangeAuditEvents", "PartnerId");
        migrationBuilder.CreateIndex("IX_FederationExchangeAuditEvents_SourceInstitutionId_OccurredAt", "FederationExchangeAuditEvents", new[] { "SourceInstitutionId", "OccurredAt" });
        migrationBuilder.CreateIndex("IX_FederationExchangeAuditEvents_DestinationInstitutionId_OccurredAt", "FederationExchangeAuditEvents", new[] { "DestinationInstitutionId", "OccurredAt" });

        migrationBuilder.Sql("""
            ALTER TABLE "FederationExchangeRecords" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "FederationExchangeRecords" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "federation_tenant_select" ON "FederationExchangeRecords"
                FOR SELECT
                USING ("SourceInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "DestinationInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "federation_tenant_insert" ON "FederationExchangeRecords"
                FOR INSERT
                WITH CHECK ("DestinationInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "FederationExchangeAuditEvents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "FederationExchangeAuditEvents" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "federation_tenant_select" ON "FederationExchangeAuditEvents"
                FOR SELECT
                USING ("SourceInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid
                    OR "DestinationInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "federation_tenant_insert" ON "FederationExchangeAuditEvents"
                FOR INSERT
                WITH CHECK ("DestinationInstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "federation_tenant_insert" ON "FederationExchangeAuditEvents";
            DROP POLICY IF EXISTS "federation_tenant_select" ON "FederationExchangeAuditEvents";
            ALTER TABLE "FederationExchangeAuditEvents" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "FederationExchangeAuditEvents" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "federation_tenant_insert" ON "FederationExchangeRecords";
            DROP POLICY IF EXISTS "federation_tenant_select" ON "FederationExchangeRecords";
            ALTER TABLE "FederationExchangeRecords" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "FederationExchangeRecords" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.DropTable("FederationExchangeAuditEvents");
        migrationBuilder.DropTable("FederationExchangeRecords");
        migrationBuilder.DropTable("FederationAccessTokens");
        migrationBuilder.DropTable("FederationPartners");
    }
}
