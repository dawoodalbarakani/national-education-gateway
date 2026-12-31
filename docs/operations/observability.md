# NEG reporting and observability

## Reporting boundaries

- National reports are restricted to `PlatformAdministrator` and `CountryAdministrator`.
- Institution workforce reports require `InstitutionAdministrator`, an active membership, and the institution tenant context set by `InstitutionTenantContextMiddleware`.
- Report periods are inclusive, default to 30 days, and are capped at 90 days.
- Responses contain aggregate counts and dates only. They do not return user IDs, member names, audit actor IDs, record IDs, reasons, or raw membership rows.
- Institution onboarding days with fewer than five new memberships are omitted to reduce small-cohort disclosure.

## OpenTelemetry configuration

Telemetry export is opt-in. Without an OTLP endpoint the API runs normally and does not attempt remote export.

Configure these variables in the API service's secret/environment settings:

| Variable | Example | Purpose |
|---|---|---|
| `OpenTelemetry__ServiceName` | `neg-api` | Stable service identity |
| `OpenTelemetry__Otlp__Endpoint` | `http://otel-collector:4317` | Internal OTLP collector endpoint |
| `OpenTelemetry__Otlp__Protocol` | `grpc` or `http/protobuf` | OTLP transport; defaults to gRPC |

Use an internal collector address and TLS/authentication where traffic crosses a trust boundary. Never commit collector credentials or bearer tokens.

### Traces and metrics

The API exports custom aggregate-report spans and .NET runtime metrics. Report spans contain only a fixed report type; no tenant IDs, user identifiers, paths, or record identifiers are attached.

Custom reporting instruments:

- `neg.reports.requests`: completed reports, tagged only with fixed `report.type` and `report.outcome` values.
- `neg.reports.duration`: report generation time in milliseconds with the same low-cardinality tags.

Do not add user, institution, ministry, request path, or record identifiers as metric labels.

### Logs

The OTLP log provider exports only the `Neg.Api.Observability.ReportingTelemetry` category. Formatted messages, scopes, and parsed state values are disabled. Application, EF Core, and authentication categories are not forwarded by this provider.

## Health

`/health/live` checks process liveness; `/health/ready` includes PostgreSQL connectivity. Telemetry export is not a readiness dependency, so a collector outage does not take the API out of service.
