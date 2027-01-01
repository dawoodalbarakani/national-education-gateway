# PostgreSQL Row-Level Security

## Scope

PostgreSQL RLS is defense-in-depth for institution-scoped authorization data. The migration enables and forces RLS on:
- InstitutionMemberships
- InstitutionMembershipLifecycleEvents
- InstitutionRoles
- MembershipRoles
- RolePermissions
- AuthorizationDecisionAudits

Each table has the same tenant policy. A row is visible or writable only when its InstitutionId matches the transaction-local PostgreSQL setting neg.tenant_id. Missing or empty tenant context yields no visible rows and rejects writes. AuthorizationDecisionAudits with a null InstitutionId are not visible through a tenant-scoped connection.

## Request context

After authentication and privileged-account MFA enforcement, InstitutionTenantContextMiddleware starts a database transaction for institution membership routes. It sets neg.tenant_id with set_config(..., true), which is transaction-local and automatically resets when the transaction ends. The middleware verifies that the institution is active/effective and that the authenticated user has an active, non-expired membership before allowing the endpoint to run. The same EF Core DbContext and transaction are used by application authorization and persistence operations.

The route identifier is not authorization by itself. It selects the tenant scope that is subsequently validated against the authenticated user's membership. The client cannot override the setting through a request header. Failed membership resolution rolls back the transaction and returns 404. Endpoint exceptions roll back the transaction.

## Runtime database role requirements

The application connection must use a dedicated PostgreSQL runtime login that is:
- NOSUPERUSER
- NOBYPASSRLS
- NOCREATEDB and NOCREATEROLE
- NOINHERIT, so ambient privileges from granted roles are not inherited
- Not a member of any role that grants BYPASSRLS or superuser privileges; NOINHERIT alone is insufficient because membership can still permit SET ROLE
- No CREATE privilege on the application schema
- Not the owner of tenant-scoped tables

The runtime role receives only the database/schema/table/sequence privileges required by the application. It must not own tenant tables. Use a separate migration/administration identity for schema changes; do not run the application with the migration owner or a superuser. CI provisions a temporary least-privilege neg_runtime role and tests policies through that connection rather than relying on the superuser test connection. The integration contract verifies all five role flags (including CREATEDB, CREATEROLE, and INHERIT), privileged role memberships, schema CREATE, and tenant-table ownership.

Example provisioning (replace database name and inject the password from a secret store):

```sql
CREATE ROLE neg_runtime LOGIN PASSWORD '<secret>'
    NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
GRANT CONNECT ON DATABASE neg_country TO neg_runtime;
GRANT USAGE ON SCHEMA public TO neg_runtime;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO neg_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO neg_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE neg_migrator IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO neg_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE neg_migrator IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO neg_runtime;
```

The application must connect as neg_runtime, not neg_migrator. Rotate the password through the deployment secret store. Do not commit connection strings or credentials.

## Bypass paths and limitations

PostgreSQL superusers and roles with BYPASSRLS can bypass row policies. A runtime login that is a member of such a role can also assume that role with SET ROLE even when NOINHERIT is set; therefore, check role membership as well as the runtime login's own flags. Table owners normally bypass RLS unless FORCE ROW LEVEL SECURITY is enabled; this migration enables FORCE on every protected table. Superusers still bypass FORCE, so application runtime credentials must never be superuser, BYPASSRLS, a member of a privileged role, or an owner of tenant tables. Migration and emergency administration identities are privileged bypass paths and must be restricted, audited, and unavailable to normal application requests.

The tenant GUC is a trusted application context, not an independent identity provider. RLS prevents accidental cross-tenant reads/writes and missing tenant predicates; it does not protect against a fully compromised application runtime that can deliberately set another tenant ID. The API middleware must continue to validate membership and the authorization service must continue to enforce permissions. Country deployments remain isolated by separate databases and credentials.

## Migration

Migration 20261229080000_EnableInstitutionRowLevelSecurity enables and forces the policies. The down migration removes the policies and disables RLS; rolling back removes a defense-in-depth security boundary and requires explicit operational authorization. Apply migrations through the controlled deployment process and verify the runtime role's rolsuper and rolbypassrls flags after provisioning.


## Data governance tables

The data-sharing policy, request, and audit tables added in migration 20261229090000 also use RLS. Policy rows are readable by owner and recipient but writable only by the owner; requests are scoped to requester/owner; audit rows are SELECT/INSERT only and have no UPDATE or DELETE policy.
