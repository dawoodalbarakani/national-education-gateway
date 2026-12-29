using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229050000_AddAdministrativeHierarchy")]
public sealed class AddAdministrativeHierarchy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdministrativeUnitTypes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ParentTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Depth = table.Column<int>(type: "integer", nullable: false),
                IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdministrativeUnitTypes", x => x.Id);
                table.UniqueConstraint(
                    "AK_AdministrativeUnitTypes_Id_ParentTypeId",
                    x => new { x.Id, x.ParentTypeId });
                table.ForeignKey(
                    "FK_AdministrativeUnitTypes_AdministrativeUnitTypes_ParentTypeId",
                    x => x.ParentTypeId,
                    "AdministrativeUnitTypes",
                    "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_AdministrativeUnitTypes_Depth", "\"Depth\" >= 0");
            });

        migrationBuilder.CreateTable(
            name: "AdministrativeUnits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                ParentTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                ParentId = table.Column<Guid>(type: "uuid", nullable: true),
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
                table.PrimaryKey("PK_AdministrativeUnits", x => x.Id);
                table.UniqueConstraint("AK_AdministrativeUnits_Id_TypeId", x => new { x.Id, x.TypeId });
                table.ForeignKey(
                    "FK_AdministrativeUnits_AdministrativeUnitTypes_TypeId_ParentTypeId",
                    x => new { x.TypeId, x.ParentTypeId },
                    "AdministrativeUnitTypes",
                    new[] { "Id", "ParentTypeId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    "FK_AdministrativeUnits_AdministrativeUnits_ParentId_ParentTypeId",
                    x => new { x.ParentId, x.ParentTypeId },
                    "AdministrativeUnits",
                    new[] { "Id", "TypeId" },
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_AdministrativeUnits_ParentPair",
                    "(\"ParentId\" IS NULL AND \"ParentTypeId\" IS NULL) OR (\"ParentId\" IS NOT NULL AND \"ParentTypeId\" IS NOT NULL)");
                table.CheckConstraint("CK_AdministrativeUnits_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnitTypes_Code",
            table: "AdministrativeUnitTypes",
            column: "Code",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnitTypes_ParentTypeId",
            table: "AdministrativeUnitTypes",
            column: "ParentTypeId");
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_TypeId_Code",
            table: "AdministrativeUnits",
            columns: new[] { "TypeId", "Code" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_ParentId_TypeId",
            table: "AdministrativeUnits",
            columns: new[] { "ParentId", "TypeId" });
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_TypeId_Status",
            table: "AdministrativeUnits",
            columns: new[] { "TypeId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_TypeId_ParentTypeId",
            table: "AdministrativeUnits",
            columns: new[] { "TypeId", "ParentTypeId" });
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_ParentId_ParentTypeId",
            table: "AdministrativeUnits",
            columns: new[] { "ParentId", "ParentTypeId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("AdministrativeUnits");
        migrationBuilder.DropTable("AdministrativeUnitTypes");
    }
}
