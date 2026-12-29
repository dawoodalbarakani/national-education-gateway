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
        migrationBuilder.AddColumn<Guid>(
            name: "PreviousParentId", table: "RegistryAuditEvents", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "NewParentId", table: "RegistryAuditEvents", type: "uuid", nullable: true);

        migrationBuilder.CreateTable(
            name: "AdministrativeUnitTypes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                LevelOrder = table.Column<int>(type: "integer", nullable: false),
                ParentTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdministrativeUnitTypes", x => x.Id);
                table.CheckConstraint("CK_AdministrativeUnitTypes_LevelOrder", "\"LevelOrder\" > 0");
                table.ForeignKey(
                    name: "FK_AdministrativeUnitTypes_AdministrativeUnitTypes_ParentTypeId",
                    column: x => x.ParentTypeId,
                    principalTable: "AdministrativeUnitTypes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AdministrativeUnits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                ParentTypeId = table.Column<Guid>(type: "uuid", nullable: true),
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
                table.CheckConstraint("CK_AdministrativeUnits_ParentPair",
                    "(\"ParentId\" IS NULL AND \"ParentTypeId\" IS NULL) OR (\"ParentId\" IS NOT NULL AND \"ParentTypeId\" IS NOT NULL)");
                table.CheckConstraint("CK_AdministrativeUnits_Validity",
                    "\"ValidTo\" IS NULL OR \"ValidTo\" >= \"ValidFrom\"");
                table.ForeignKey(
                    name: "FK_AdministrativeUnits_AdministrativeUnitTypes_TypeId",
                    column: x => x.TypeId,
                    principalTable: "AdministrativeUnitTypes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AdministrativeUnits_AdministrativeUnits_ParentId_ParentTypeId",
                    columns: x => new { x.ParentId, x.ParentTypeId },
                    principalTable: "AdministrativeUnits",
                    principalColumns: new[] { "Id", "TypeId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnitTypes_Key",
            table: "AdministrativeUnitTypes",
            column: "Key",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnitTypes_LevelOrder",
            table: "AdministrativeUnitTypes",
            column: "LevelOrder",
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
            name: "IX_AdministrativeUnits_ParentId_ParentTypeId",
            table: "AdministrativeUnits",
            columns: new[] { "ParentId", "ParentTypeId" });
        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeUnits_ParentId_Status",
            table: "AdministrativeUnits",
            columns: new[] { "ParentId", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("AdministrativeUnits");
        migrationBuilder.DropColumn(name: "PreviousParentId", table: "RegistryAuditEvents");
        migrationBuilder.DropColumn(name: "NewParentId", table: "RegistryAuditEvents");
        migrationBuilder.DropTable("AdministrativeUnitTypes");
    }
}
