# Tenant isolation verification matrix

## Enforcement layers

Institution isolation is enforced at four independent application/database boundaries:

1. **HTTP tenant resolution** — route institution ID is only a selector; authenticated identity, active institution state, and active non-expired membership are required. Client headers cannot establish tenant authority.
2. **Application authorization** — institution-scoped permission evaluation validates the resolved tenant and resource context, fails closed, and records authorization decisions.
3. **Persistence write guard** — HTTP writes to tenant-scoped entities require a resolved request tenant and reject entity tenant IDs outside that context.
4. **PostgreSQL RLS** — tenant tables use ENABLE and FORCE ROW LEVEL SECURITY with transaction-local `neg.tenant_id`; runtime credentials are non-superuser, NOBYPASSRLS, and are not table owners.

## Automated coverage

| Boundary | Existing / added regression coverage |
|---|---|
| Authenticated membership and spoofed `X-Institution-Id` | `TenantContextTests.Tenant_context_uses_authenticated_membership_and_ignores_spoofed_headers` |
| Expired / inactive membership | `TenantContextTests.Tenant_context_rejects_memberships_that_are_expired_or_not_active` |
| Scoped permissions, department, clearance, expiration, institution mismatch | `AuthorizationTests` |
| Runtime role cannot bypass RLS; table policies, tenant reads/writes, cross-tenant mutation | `InstitutionRowLevelSecurityTests.Runtime_role_is_forced_through_RLS_and_cannot_read_or_write_another_tenant` |
| Runtime role has no CREATEDB/CREATEROLE/INHERIT, no privileged-role membership, no schema CREATE, and does not own tenant tables | `InstitutionRowLevelSecurityTests.Runtime_role_has_no_database_or_role_admin_privileges_or_privileged_role_memberships` |
| Transaction-local tenant GUC reset after commit and rollback, including same-connection reuse | `PostgreSqlTenantSettingLifecycleTests.Tenant_setting_is_transaction_local_and_does_not_leak_when_a_connection_is_reused` |

## Runtime connection requirements

The RLS integration tests must use `NEG_RLS_TEST_DATABASE` configured for a dedicated runtime login. Do not point this variable at the migration owner, a superuser, or a role with `BYPASSRLS`. The test verifies the tenant GUC lifecycle on the same PostgreSQL connection across successive transactions so a pooled connection cannot retain a prior request's tenant selection.

## Operational acceptance

- Provision application credentials independently from migration credentials.
- Verify `rolsuper = false`, `rolcreatedb = false`, `rolcreaterole = false`, `rolinherit = false`, and `rolbypassrls = false`.
- Verify no membership (including SET ROLE capability) in a superuser or BYPASSRLS role, no CREATE on the application schema, and no ownership of tenant tables.
- Apply migrations with the migration identity; serve application traffic with the restricted runtime identity.
- Keep tenant context transaction-local and never accept it from request headers.
- Test both read and write denial for cross-tenant access using the runtime role.
- Treat any RLS rollback or runtime role privilege change as a security-sensitive operational change requiring review.


Security findings severity, triage targets, false-positive evidence, and remediation workflow: [Security Findings and Response](security-findings-response.md).
