using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229020000_AddInstitutionAuthorization")]
public sealed class AddInstitutionAuthorization : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "InstitutionMemberships",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                ClearanceLevel = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InstitutionMemberships", x => x.Id);
                table.UniqueConstraint(
                    "AK_InstitutionMemberships_Id_InstitutionId",
                    x => new { x.Id, x.InstitutionId });
                table.ForeignKey(
                    "FK_InstitutionMemberships_AspNetUsers_UserId",
                    x => x.UserId,
                    "AspNetUsers",
                    "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint(
                    "CK_InstitutionMemberships_ClearanceLevel",
                    "\"ClearanceLevel\" >= 0 AND \"ClearanceLevel\" <= 4");
            });

        migrationBuilder.CreateTable(
            name: "InstitutionRoles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                IsSystemRole = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InstitutionRoles", x => x.Id);
                table.UniqueConstraint(
                    "AK_InstitutionRoles_Id_InstitutionId",
                    x => new { x.Id, x.InstitutionId });
            });

        migrationBuilder.CreateTable(
            name: "AuthorizationDecisionAudits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: true),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: true),
                ResourceId = table.Column<Guid>(type: "uuid", nullable: true),
                ResourceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PermissionKey = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                Allowed = table.Column<bool>(type: "boolean", nullable: false),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                EvaluatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AuthorizationDecisionAudits", x => x.Id));

        migrationBuilder.CreateTable(
            name: "MembershipRoles",
            columns: table => new
            {
                MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MembershipRoles", x => new { x.MembershipId, x.RoleId });
                table.ForeignKey(
                    "FK_MembershipRoles_InstitutionMemberships_MembershipId_InstitutionId",
                    x => new { x.MembershipId, x.InstitutionId },
                    "InstitutionMemberships",
                    new[] { "Id", "InstitutionId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    "FK_MembershipRoles_InstitutionRoles_RoleId_InstitutionId",
                    x => new { x.RoleId, x.InstitutionId },
                    "InstitutionRoles",
                    new[] { "Id", "InstitutionId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RolePermissions",
            columns: table => new
            {
                RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Permission = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RolePermissions", x => new { x.RoleId, x.Permission });
                table.ForeignKey(
                    "FK_RolePermissions_InstitutionRoles_RoleId_InstitutionId",
                    x => new { x.RoleId, x.InstitutionId },
                    "InstitutionRoles",
                    new[] { "Id", "InstitutionId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMemberships_UserId_InstitutionId",
            table: "InstitutionMemberships",
            columns: new[] { "UserId", "InstitutionId" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMemberships_InstitutionId_Status",
            table: "InstitutionMemberships",
            columns: new[] { "InstitutionId", "Status" });
        migrationBuilder.CreateIndex(
            name: "IX_InstitutionRoles_InstitutionId_Key",
            table: "InstitutionRoles",
            columns: new[] { "InstitutionId", "Key" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_MembershipRoles_InstitutionId_RoleId",
            table: "MembershipRoles",
            columns: new[] { "InstitutionId", "RoleId" });
        migrationBuilder.CreateIndex(
            name: "IX_MembershipRoles_MembershipId_InstitutionId",
            table: "MembershipRoles",
            columns: new[] { "MembershipId", "InstitutionId" });
        migrationBuilder.CreateIndex(
            name: "IX_MembershipRoles_RoleId_InstitutionId",
            table: "MembershipRoles",
            columns: new[] { "RoleId", "InstitutionId" });
        migrationBuilder.CreateIndex(
            name: "IX_RolePermissions_RoleId_InstitutionId",
            table: "RolePermissions",
            columns: new[] { "RoleId", "InstitutionId" });
        migrationBuilder.CreateIndex(
            name: "IX_RolePermissions_InstitutionId_Permission",
            table: "RolePermissions",
            columns: new[] { "InstitutionId", "Permission" });
        migrationBuilder.CreateIndex(
            name: "IX_AuthorizationDecisionAudits_InstitutionId_EvaluatedAt",
            table: "AuthorizationDecisionAudits",
            columns: new[] { "InstitutionId", "EvaluatedAt" });
        migrationBuilder.CreateIndex(
            name: "IX_AuthorizationDecisionAudits_UserId_EvaluatedAt",
            table: "AuthorizationDecisionAudits",
            columns: new[] { "UserId", "EvaluatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("AuthorizationDecisionAudits");
        migrationBuilder.DropTable("MembershipRoles");
        migrationBuilder.DropTable("RolePermissions");
        migrationBuilder.DropTable("InstitutionMemberships");
        migrationBuilder.DropTable("InstitutionRoles");
    }
}
