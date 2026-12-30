# Production readiness and operations runbook

This runbook applies to each independent country deployment. Keep country-specific endpoints, credentials, backup locations, retention, and recovery objectives in that deployment's secret manager and operations records; do not commit them here.

## Health probes

The API exposes unauthenticated, diagnostic-safe probes:

| Path | Purpose | Dependency checks | Expected use |
|---|---|---|---|
| /health/live | Process liveness | Process only | Container/orchestrator restart decision |
| /health/ready | Traffic readiness | PostgreSQL | Load-balancer and deployment readiness |
| /health | Backward-compatible readiness alias | PostgreSQL | Existing monitors during migration |

Responses contain only an overall status and check name/status/duration. They intentionally omit exception messages, connection strings, SQL details, credentials, and stack traces. Unhealthy readiness returns HTTP 503; liveness does not depend on PostgreSQL, so a database outage does not trigger a restart loop.

The API container has a Docker HEALTHCHECK against /health/live. Configure Coolify's external readiness/health probe to use /health/ready and port 8080 on the container network. Do not use liveness as a readiness signal.

## Secrets and deployment configuration

- Supply ConnectionStrings__NegDatabase to the API as a deployment secret, never as a committed file or image build argument.
- Use a dedicated non-superuser runtime database role with no BYPASSRLS; grant only the permissions needed by the running application. Tenant tables must remain protected by enabled and forced RLS.
- Keep schema migration authority separate from the runtime role. Supply NEG_MIGRATION_DATABASE as a deployment secret for the entrypoint's EF migration bundle; the API process continues to use ConnectionStrings__NegDatabase. Do not grant DDL privileges to the normal application role. The entrypoint retains a compatibility fallback to the runtime connection when NEG_MIGRATION_DATABASE is absent; production deployments must set the dedicated migration secret.
- Keep OIDC client secrets, cookie/data-protection keys, and any federation or connector credentials in the deployment secret store. Restrict access by environment and rotate them under the country's operational policy.
- Set ASPNETCORE_ENVIRONMENT=Production, terminate TLS at the trusted ingress, and ensure forwarded headers are configured only for known proxies before relying on forwarded client IPs or HTTPS scheme.
- For the current NEG deployment topology, use neg.momken.com for the web application and apineg.momken.com for the API. Do not configure api.neg.momken.com. Keep CORS and frontend API-origin configuration aligned with those actual origins.

## Release and migration procedure

1. Confirm the target image/commit and the CI Required Quality Gate are successful.
2. Verify a recent database backup and that the latest restore drill completed successfully before applying schema changes.
3. Confirm the migration credential is available to the one-off migration step and the runtime credential remains least-privileged.
4. Apply the EF Core migration bundle once per database, then start/roll out API instances. Avoid concurrent independent migration runners.
5. Verify /health/live and /health/ready, then smoke-test username/password authentication, MFA enforcement for privileged roles, and an authorized tenant-scoped read/write path.
6. Monitor application errors, PostgreSQL availability, migration output, and tenant/RLS authorization failures. Roll back application code only when schema compatibility permits; prefer a forward fix for irreversible data migrations.

## PostgreSQL backup and restore

Use a trusted PostgreSQL client matching the server major version. Run backups from a host with network access to the target database; do not expose database ports publicly.

Example custom-format backup:

    pg_dump --format=custom --no-owner --no-acl --file=neg-$(date -u +%Y%m%dT%H%M%SZ).dump "$NEG_BACKUP_DATABASE_URL"

Validate archive readability before transferring it to encrypted, access-controlled storage:

    pg_restore --list neg-backup.dump >/dev/null

Restore drills must target a disposable isolated database, never production:

    createdb --maintenance-db "$NEG_RESTORE_ADMIN_URL" neg_restore_drill
    pg_restore --exit-on-error --no-owner --no-acl --dbname="$NEG_RESTORE_DATABASE_URL" neg-backup.dump

After a restore drill, verify EF migration state, required reference/configuration data, authentication, and tenant RLS behavior using non-production test identities. Record the backup timestamp, source deployment, restore duration, verification outcome, and any gaps. Define and approve country-specific RPO/RTO and retention before production launch; this repository does not prescribe unverified values.

## Incident safeguards

- Never paste secrets, full connection strings, authentication cookies, tokens, or learner/staff data into logs or issue comments.
- Preserve trace identifiers from ProblemDetails when correlating API failures with server logs.
- Treat unexpected readiness failures as an operational incident; do not bypass RLS, elevate the runtime role, or disable tenant filters to restore service.
- Before any destructive database operation, obtain the deployment owner's approval and verify the target environment twice.
- A successful CI run does not prove that GitHub branch protection is enforced. Require the CI / Required quality gate check on main through repository rules and verify the rule in GitHub settings.
