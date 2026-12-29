using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229070000_AddOrganizationLifecycleManagement")]
public sealed class AddOrganizationLifecycleManagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "MergedIntoId",
            table: "MinistryAuthorities",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "MergedIntoId",
            table: "EducationalInstitutions",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "RelatedRecordId",
            table: "RegistryAuditEvents",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MinistryAuthorities_MergedIntoId",
            table: "MinistryAuthorities",
            column: "MergedIntoId");
        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutions_MergedIntoId",
            table: "EducationalInstitutions",
            column: "MergedIntoId");

        migrationBuilder.AddForeignKey(
            name: "FK_MinistryAuthorities_MinistryAuthorities_MergedIntoId",
            table: "MinistryAuthorities",
            column: "MergedIntoId",
            principalTable: "MinistryAuthorities",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_EducationalInstitutions_EducationalInstitutions_MergedIntoId",
            table: "EducationalInstitutions",
            column: "MergedIntoId",
            principalTable: "EducationalInstitutions",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MinistryAuthorities_MinistryAuthorities_MergedIntoId",
            table: "MinistryAuthorities");
        migrationBuilder.DropForeignKey(
            name: "FK_EducationalInstitutions_EducationalInstitutions_MergedIntoId",
            table: "EducationalInstitutions");
        migrationBuilder.DropIndex(
            name: "IX_MinistryAuthorities_MergedIntoId",
            table: "MinistryAuthorities");
        migrationBuilder.DropIndex(
            name: "IX_EducationalInstitutions_MergedIntoId",
            table: "EducationalInstitutions");
        migrationBuilder.DropColumn(name: "MergedIntoId", table: "MinistryAuthorities");
        migrationBuilder.DropColumn(name: "MergedIntoId", table: "EducationalInstitutions");
        migrationBuilder.DropColumn(name: "RelatedRecordId", table: "RegistryAuditEvents");
    }
}
