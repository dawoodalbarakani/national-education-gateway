using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Neg.Api.Persistence;

namespace Neg.Api.Persistence.Migrations;

[DbContext(typeof(NegDbContext))]
[Migration("20261229080000_EnableInstitutionRowLevelSecurity")]
public sealed class EnableInstitutionRowLevelSecurity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "InstitutionMemberships" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionMemberships" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "InstitutionMemberships"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "InstitutionMembershipLifecycleEvents" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionMembershipLifecycleEvents" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "InstitutionMembershipLifecycleEvents"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "InstitutionRoles" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionRoles" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "InstitutionRoles"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "MembershipRoles" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "MembershipRoles" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "MembershipRoles"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "RolePermissions" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "RolePermissions" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "RolePermissions"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);

        migrationBuilder.Sql("""
            ALTER TABLE "AuthorizationDecisionAudits" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "AuthorizationDecisionAudits" FORCE ROW LEVEL SECURITY;
            CREATE POLICY "institution_tenant_isolation" ON "AuthorizationDecisionAudits"
                USING ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid)
                WITH CHECK ("InstitutionId" IS NOT NULL
                    AND "InstitutionId" = NULLIF(current_setting('neg.tenant_id', true), '')::uuid);
            """);    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "InstitutionMemberships";
            ALTER TABLE "InstitutionMemberships" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionMemberships" DISABLE ROW LEVEL SECURITY;
            """);

        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "InstitutionMembershipLifecycleEvents";
            ALTER TABLE "InstitutionMembershipLifecycleEvents" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionMembershipLifecycleEvents" DISABLE ROW LEVEL SECURITY;
            """);

        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "InstitutionRoles";
            ALTER TABLE "InstitutionRoles" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "InstitutionRoles" DISABLE ROW LEVEL SECURITY;
            """);

        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "MembershipRoles";
            ALTER TABLE "MembershipRoles" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "MembershipRoles" DISABLE ROW LEVEL SECURITY;
            """);

        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "RolePermissions";
            ALTER TABLE "RolePermissions" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "RolePermissions" DISABLE ROW LEVEL SECURITY;
            """);

        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS "institution_tenant_isolation" ON "AuthorizationDecisionAudits";
            ALTER TABLE "AuthorizationDecisionAudits" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "AuthorizationDecisionAudits" DISABLE ROW LEVEL SECURITY;
            """);    }
}
