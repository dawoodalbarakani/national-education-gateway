using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261231020000_AddReportingIndexes")]
public sealed class AddReportingIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_RegistryAuditEvents_OccurredAt",
            table: "RegistryAuditEvents",
            column: "OccurredAt");
        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMemberships_InstitutionId_CreatedAt",
            table: "InstitutionMemberships",
            columns: new[] { "InstitutionId", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_RegistryAuditEvents_OccurredAt", table: "RegistryAuditEvents");
        migrationBuilder.DropIndex(name: "IX_InstitutionMemberships_InstitutionId_CreatedAt", table: "InstitutionMemberships");
    }
}
