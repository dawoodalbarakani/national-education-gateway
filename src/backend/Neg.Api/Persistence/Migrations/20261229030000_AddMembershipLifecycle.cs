using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229030000_AddMembershipLifecycle")]
public sealed class AddMembershipLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ValidFrom",
            table: "InstitutionMemberships",
            type: "timestamp with time zone",
            nullable: false,
            defaultValueSql: "CURRENT_TIMESTAMP");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "UpdatedAt",
            table: "InstitutionMemberships",
            type: "timestamp with time zone",
            nullable: false,
            defaultValueSql: "CURRENT_TIMESTAMP");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RevokedAt",
            table: "InstitutionMemberships",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RevokedByUserId",
            table: "InstitutionMemberships",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "InstitutionMembershipLifecycleEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                PreviousStatus = table.Column<int>(type: "integer", nullable: true),
                NewStatus = table.Column<int>(type: "integer", nullable: false),
                EventType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InstitutionMembershipLifecycleEvents", x => x.Id);
                table.ForeignKey(
                    "FK_InstitutionMembershipLifecycleEvents_InstitutionMemberships_MembershipId_InstitutionId",
                    x => new { x.MembershipId, x.InstitutionId },
                    "InstitutionMemberships",
                    new[] { "Id", "InstitutionId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMembershipLifecycleEvents_ActorUserId_OccurredAt",
            table: "InstitutionMembershipLifecycleEvents",
            columns: new[] { "ActorUserId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMembershipLifecycleEvents_MembershipId_InstitutionId",
            table: "InstitutionMembershipLifecycleEvents",
            columns: new[] { "MembershipId", "InstitutionId" });

        migrationBuilder.CreateIndex(
            name: "IX_InstitutionMembershipLifecycleEvents_InstitutionId_MembershipId_OccurredAt",
            table: "InstitutionMembershipLifecycleEvents",
            columns: new[] { "InstitutionId", "MembershipId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("InstitutionMembershipLifecycleEvents");

        migrationBuilder.DropColumn(name: "RevokedAt", table: "InstitutionMemberships");
        migrationBuilder.DropColumn(name: "RevokedByUserId", table: "InstitutionMemberships");
        migrationBuilder.DropColumn(name: "UpdatedAt", table: "InstitutionMemberships");
        migrationBuilder.DropColumn(name: "ValidFrom", table: "InstitutionMemberships");
    }
}
