# Integration Connector Lifecycle

## Ownership and tenant boundary

Every connector belongs to exactly one institution in the current country deployment. Connector registration, configuration, health history, audit events, and lifecycle transitions are institution-scoped. The institution tenant middleware establishes `neg.tenant_id`; PostgreSQL RLS and the persistence write guard independently enforce the same boundary. Connector rows cannot be physically deleted through the runtime role; retire them instead.

## Lifecycle state machine

- `Draft`: registered but not configured; no credentials reference or adapter configuration is assumed.
- `Configured`: configuration and an external credentials reference have been validated.
- `Enabled`: operationally active; entry requires a recent healthy health report.
- `Disabled`: not active; can be reconfigured or re-enabled after a new healthy report.
- `Retired`: terminal state; configuration and lifecycle changes are rejected.

Allowed transitions:
- Draft → Configured or Retired.
- Configured → Enabled or Retired.
- Enabled → Disabled.
- Disabled → Configured, Enabled, or Retired.
- Enabled → Retired is not allowed; disable first.
- Retired has no outgoing transitions.

Configuration changes are allowed only in Draft, Configured, or Disabled and return the connector to Configured. Re-enabling requires the latest health report to be Healthy, no older than 15 minutes, and newer than the latest configuration or lifecycle update. A new Unhealthy report automatically disables an Enabled connector. Degraded health is observable but does not automatically disable it.

## Configuration and secrets

The configuration is a JSON object limited to 64 KiB. Sensitive property names such as password, secret, token, API key, private key, credential, and client secret are rejected recursively. Credential-like literal strings and URL userinfo are rejected. Credentials are never stored in connector configuration or audit text.

`CredentialsReference` must be an absolute reference using one of the supported schemes: `vault`, `aws-secretsmanager`, `azure-keyvault`, or `gcp-secretmanager`. The reference is metadata only; the NEG core does not resolve the secret or persist its value. Secret-manager access belongs in a dedicated adapter/runtime integration. Query strings, fragments, and embedded userinfo are not accepted in references.

The connector API contract version is `1.0`. Provider versions use a numeric semantic version form (for example `2.4.1`). Unsupported contract versions are rejected. Connector configuration and credentials references are returned only to authorized members of the owning institution.

## Health and observability

Authorized connector operators record health events with status (`Unknown`, `Healthy`, `Degraded`, `Unhealthy`), optional latency, reason code, bounded details, actor, timestamp, and correlation ID. Health and audit events are append-only at the RLS layer. Health reports are evidence supplied by a trusted adapter or operator; this release does not execute arbitrary outbound health probes or resolve secrets itself.

## Authorization

The connector API requires an authenticated institution member and the corresponding institution permission:
- `connectors:read:any` — list connectors and health history.
- `connectors:manage:any` — register, configure, enable, disable, and retire.
- `connectors:health:any` — record health reports.

All mutations are audited. State changes require a reason. Audit reasons and health details reject credential-like literals.

## API routes

- GET `/api/v1/institutions/{institutionId}/connectors/contracts`
- POST `/api/v1/institutions/{institutionId}/connectors`
- GET `/api/v1/institutions/{institutionId}/connectors`
- GET `/api/v1/institutions/{institutionId}/connectors/{connectorId}`
- PUT `/api/v1/institutions/{institutionId}/connectors/{connectorId}/configuration`
- POST `/api/v1/institutions/{institutionId}/connectors/{connectorId}/health-checks`
- GET `/api/v1/institutions/{institutionId}/connectors/{connectorId}/health-checks`
- GET `/api/v1/institutions/{institutionId}/connectors/{connectorId}/audit-events`
- POST `/api/v1/institutions/{institutionId}/connectors/{connectorId}/enable`
- POST `/api/v1/institutions/{institutionId}/connectors/{connectorId}/disable`
- POST `/api/v1/institutions/{institutionId}/connectors/{connectorId}/retire`

## Operational boundary

This module provides the connector registry, configuration metadata, lifecycle state machine, health reporting, and tenant-safe audit. It does not ship vendor-specific SIS/LMS/ERP drivers, execute arbitrary remote probes, or connect to a secret manager. Those capabilities are adapter implementations and deployment integrations that must use the contract and external secret references without bypassing institution authorization or data-sharing policy enforcement.
