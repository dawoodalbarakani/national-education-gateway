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

NEG uses a dedicated encrypted backup job, not an unencrypted local `pg_dump` file. The baseline recovery objectives are RPO ≤ 60 minutes and RTO ≤ 240 minutes for database restore/verification on a pre-provisioned recovery target per country deployment. The scheduled health check and restore drill enforce those database-level objectives; the country incident exercise must separately measure infrastructure provisioning and traffic-cutover time for end-to-end RTO. See [Backup and disaster recovery](./backup-and-disaster-recovery.md) for the deployment-scoped Restic repository, least-privilege backup/restore roles, Coolify schedules, retention, integrity checks, and evidence procedure. A release or migration must not proceed if the latest verified backup is stale or the latest restore drill has failed.

## Incident safeguards

- Never paste secrets, full connection strings, authentication cookies, tokens, or learner/staff data into logs or issue comments.
- Preserve trace identifiers from ProblemDetails when correlating API failures with server logs.
- Treat unexpected readiness failures as an operational incident; do not bypass RLS, elevate the runtime role, or disable tenant filters to restore service.
- Before any destructive database operation, obtain the deployment owner's approval and verify the target environment twice.
- A successful CI run does not prove that GitHub branch protection is enforced. Require the CI / Required quality gate check on main through repository rules and verify the rule in GitHub settings.
