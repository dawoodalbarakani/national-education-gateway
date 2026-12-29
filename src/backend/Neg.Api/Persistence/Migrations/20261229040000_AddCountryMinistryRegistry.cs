using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229040000_AddCountryMinistryRegistry")]
public sealed class AddCountryMinistryRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CountryDeploymentProfiles",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                CountryName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                TimeZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CountryDeploymentProfiles", x => x.Id);
                table.CheckConstraint("CK_CountryDeploymentProfiles_Singleton", "\"Id\" = 1");
                table.CheckConstraint("CK_CountryDeploymentProfiles_CountryCode",
                    "char_length(\"CountryCode\") = 2 AND \"CountryCode\" = upper(\"CountryCode\")");
            });

        migrationBuilder.CreateTable(
            name: "MinistryAuthorities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MinistryAuthorities", x => x.Id);
                table.CheckConstraint("CK_MinistryAuthorities_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });

        migrationBuilder.CreateTable(
            name: "RegistryAuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RecordType = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                RecordId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                PreviousStatus = table.Column<int>(type: "integer", nullable: true),
                NewStatus = table.Column<int>(type: "integer", nullable: true),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_RegistryAuditEvents", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_CountryDeploymentProfiles_CountryCode",
            table: "CountryDeploymentProfiles",
            column: "CountryCode",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_MinistryAuthorities_Code",
            table: "MinistryAuthorities",
            column: "Code",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_MinistryAuthorities_Status_Code",
            table: "MinistryAuthorities",
            columns: new[] { "Status", "Code" });
        migrationBuilder.CreateIndex(
            name: "IX_RegistryAuditEvents_RecordType_RecordId_OccurredAt",
            table: "RegistryAuditEvents",
            columns: new[] { "RecordType", "RecordId", "OccurredAt" });
        migrationBuilder.CreateIndex(
            name: "IX_RegistryAuditEvents_ActorUserId_OccurredAt",
            table: "RegistryAuditEvents",
            columns: new[] { "ActorUserId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("RegistryAuditEvents");
        migrationBuilder.DropTable("MinistryAuthorities");
        migrationBuilder.DropTable("CountryDeploymentProfiles");
    }
}
