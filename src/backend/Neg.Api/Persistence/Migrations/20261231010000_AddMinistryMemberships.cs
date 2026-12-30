using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261231010000_AddMinistryMemberships")]
public sealed class AddMinistryMemberships : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MinistryMemberships",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                MinistryAuthorityId = table.Column<Guid>(type: "uuid", nullable: false),
                Role = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MinistryMemberships", x => x.Id);
                table.ForeignKey("FK_MinistryMemberships_AspNetUsers_UserId", x => x.UserId, "AspNetUsers", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MinistryMemberships_MinistryAuthorities_MinistryAuthorityId", x => x.MinistryAuthorityId, "MinistryAuthorities", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_MinistryMemberships_Validity", "\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"ValidFrom\"");
            });

        migrationBuilder.CreateIndex("IX_MinistryMemberships_UserId_MinistryAuthorityId", "MinistryMemberships", new[] { "UserId", "MinistryAuthorityId" }, unique: true, filter: "\"Status\" <> 3");
        migrationBuilder.CreateIndex("IX_MinistryMemberships_MinistryAuthorityId_Status_ExpiresAt", "MinistryMemberships", new[] { "MinistryAuthorityId", "Status", "ExpiresAt" });
        migrationBuilder.Sql("""
            ALTER TABLE "MinistryMemberships" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "MinistryMemberships" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "ministry_authority_isolation" ON "MinistryMemberships"
                USING ("MinistryAuthorityId" = NULLIF(current_setting('neg.ministry_id', true), '')::uuid)
                WITH CHECK ("MinistryAuthorityId" = NULLIF(current_setting('neg.ministry_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP POLICY IF EXISTS \"ministry_authority_isolation\" ON \"MinistryMemberships\"; ALTER TABLE \"MinistryMemberships\" NO FORCE ROW LEVEL SECURITY; ALTER TABLE \"MinistryMemberships\" DISABLE ROW LEVEL SECURITY;");
        migrationBuilder.DropTable("MinistryMemberships");
    }
}
