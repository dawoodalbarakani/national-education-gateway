# Aggregate reporting API v1

All routes are versioned under `/api/v1` and return aggregate data only.

## National registry report

`GET /api/v1/reports/national/registry?from=YYYY-MM-DD&to=YYYY-MM-DD`

Authorization: `PlatformAdministrator` or `CountryAdministrator`, with the platform's privileged-account MFA requirement.

The optional inclusive date range defaults to the most recent 30 days and cannot exceed 90 days. The response contains current national registry totals, audit-event totals by record type, and daily event counts. Actor IDs, record IDs, reasons, and raw audit events are never returned.

## Institution workforce report

`GET /api/v1/institutions/{institutionId}/reports/workforce?from=YYYY-MM-DD&to=YYYY-MM-DD`

Authorization: `InstitutionAdministrator` plus an active membership in the institution identified by the route. The tenant middleware verifies the institution and membership, opens a transaction, and sets transaction-local `neg.tenant_id` before the handler queries `InstitutionMemberships`. PostgreSQL FORCE RLS remains enforced.

The response includes membership status totals and daily onboarding counts. Daily cohorts below five are omitted; only the number of suppressed days is returned. User identifiers and member details are excluded.

## Error behavior

- `401`: no authenticated session.
- `403`: authenticated user lacks the required administrator role or privileged MFA enrollment.
- `404`: institution is unknown, inactive, or not accessible through an active institution membership.
- `400`: invalid or reversed date range, or a range longer than 90 days.

## Telemetry

Report generation emits custom `neg.reports.requests` and `neg.reports.duration` metrics and a custom trace span. Only fixed report type/outcome labels are attached. See [operations observability](../operations/observability.md) for OTLP configuration and privacy constraints.
