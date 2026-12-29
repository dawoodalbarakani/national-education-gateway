using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229110000_AddIntegrationConnectorLifecycle")]
public sealed class AddIntegrationConnectorLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "IntegrationConnectors",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Type = table.Column<int>(type: "integer", nullable: false),
                Provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ContractVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ProviderVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false),
                CredentialsReference = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IntegrationConnectors", x => x.Id);
                table.CheckConstraint("CK_IntegrationConnectors_Status", "\"Status\" BETWEEN 1 AND 5");
                table.CheckConstraint("CK_IntegrationConnectors_Type", "\"Type\" BETWEEN 1 AND 7");
                table.ForeignKey(
                    name: "FK_IntegrationConnectors_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ConnectorHealthEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConnectorId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                LatencyMs = table.Column<int>(type: "integer", nullable: true),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Details = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CheckedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConnectorHealthEvents", x => x.Id);
                table.CheckConstraint("CK_ConnectorHealthEvents_Status", "\"Status\" BETWEEN 0 AND 3");
                table.CheckConstraint("CK_ConnectorHealthEvents_Latency", "\"LatencyMs\" IS NULL OR (\"LatencyMs\" >= 0 AND \"LatencyMs\" <= 120000)");
                table.ForeignKey(
                    name: "FK_ConnectorHealthEvents_IntegrationConnectors_ConnectorId",
                    column: x => x.ConnectorId,
                    principalTable: "IntegrationConnectors",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ConnectorHealthEvents_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ConnectorAuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConnectorId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConnectorAuditEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_ConnectorAuditEvents_IntegrationConnectors_ConnectorId",
                    column: x => x.ConnectorId,
                    principalTable: "IntegrationConnectors",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ConnectorAuditEvents_EducationalInstitutions_InstitutionId",
                    column: x => x.InstitutionId,
                    principalTable: "EducationalInstitutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_IntegrationConnectors_InstitutionId_Key",
            "IntegrationConnectors", new[] { "InstitutionId", "Key" }, unique: true);
        migrationBuilder.CreateIndex("IX_IntegrationConnectors_InstitutionId_Status",
            "IntegrationConnectors", new[] { "InstitutionId", "Status" });
        migrationBuilder.CreateIndex("IX_ConnectorHealthEvents_ConnectorId",
            "ConnectorHealthEvents", "ConnectorId");
        migrationBuilder.CreateIndex("IX_ConnectorHealthEvents_InstitutionId_ConnectorId_CheckedAt",
            "ConnectorHealthEvents", new[] { "InstitutionId", "ConnectorId", "CheckedAt" });
        migrationBuilder.CreateIndex("IX_ConnectorAuditEvents_ConnectorId",
            "ConnectorAuditEvents", "ConnectorId");
        migrationBuilder.CreateIndex("IX_ConnectorAuditEvents_InstitutionId_ConnectorId_OccurredAt",
            "ConnectorAuditEvents", new[] { "InstitutionId", "ConnectorId", "OccurredAt" });

        migrationBuilder.Sql("""
            ALTER TABLE "IntegrationConnectors" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "IntegrationConnectors" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "connector_tenant_select" ON "IntegrationConnectors"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "connector_tenant_insert" ON "IntegrationConnectors"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "connector_tenant_update" ON "IntegrationConnectors"
                FOR UPDATE
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "ConnectorHealthEvents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ConnectorHealthEvents" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "connector_tenant_select" ON "ConnectorHealthEvents"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "connector_tenant_insert" ON "ConnectorHealthEvents"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "ConnectorAuditEvents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "ConnectorAuditEvents" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "connector_tenant_select" ON "ConnectorAuditEvents"
                FOR SELECT
                USING ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            CREATE POLICY "connector_tenant_insert" ON "ConnectorAuditEvents"
                FOR INSERT
                WITH CHECK ("InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "connector_tenant_insert" ON "ConnectorAuditEvents";
            DROP POLICY IF EXISTS "connector_tenant_select" ON "ConnectorAuditEvents";
            ALTER TABLE "ConnectorAuditEvents" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ConnectorAuditEvents" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "connector_tenant_insert" ON "ConnectorHealthEvents";
            DROP POLICY IF EXISTS "connector_tenant_select" ON "ConnectorHealthEvents";
            ALTER TABLE "ConnectorHealthEvents" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "ConnectorHealthEvents" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "connector_tenant_update" ON "IntegrationConnectors";
            DROP POLICY IF EXISTS "connector_tenant_insert" ON "IntegrationConnectors";
            DROP POLICY IF EXISTS "connector_tenant_select" ON "IntegrationConnectors";
            ALTER TABLE "IntegrationConnectors" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "IntegrationConnectors" DISABLE ROW LEVEL SECURITY;
            """);
        migrationBuilder.DropTable("ConnectorAuditEvents");
        migrationBuilder.DropTable("ConnectorHealthEvents");
        migrationBuilder.DropTable("IntegrationConnectors");
    }
}
