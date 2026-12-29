using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229060000_AddEducationalInstitutionRegistry")]
public sealed class AddEducationalInstitutionRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EducationalInstitutionTypes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_EducationalInstitutionTypes", x => x.Id));

        migrationBuilder.CreateTable(
            name: "EducationalInstitutions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                OfficialName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                InstitutionTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                MinistryAuthorityId = table.Column<Guid>(type: "uuid", nullable: false),
                AdministrativeUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                OwnershipType = table.Column<int>(type: "integer", nullable: false),
                OwnerName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EducationalInstitutions", x => x.Id);
                table.CheckConstraint("CK_EducationalInstitutions_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
                table.ForeignKey(
                    name: "FK_EducationalInstitutions_EducationalInstitutionTypes_InstitutionTypeId",
                    column: x => x.InstitutionTypeId,
                    principalTable: "EducationalInstitutionTypes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EducationalInstitutions_MinistryAuthorities_MinistryAuthorityId",
                    column: x => x.MinistryAuthorityId,
                    principalTable: "MinistryAuthorities",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EducationalInstitutions_AdministrativeUnits_AdministrativeUnitId",
                    column: x => x.AdministrativeUnitId,
                    principalTable: "AdministrativeUnits",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutionTypes_Key",
            table: "EducationalInstitutionTypes",
            column: "Key",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutions_Code",
            table: "EducationalInstitutions",
            column: "Code",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutions_InstitutionTypeId",
            table: "EducationalInstitutions",
            column: "InstitutionTypeId");
        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutions_MinistryAuthorityId_Status",
            table: "EducationalInstitutions",
            columns: new[] { "MinistryAuthorityId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_EducationalInstitutions_AdministrativeUnitId_Status",
            table: "EducationalInstitutions",
            columns: new[] { "AdministrativeUnitId", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("EducationalInstitutions");
        migrationBuilder.DropTable("EducationalInstitutionTypes");
    }
}
