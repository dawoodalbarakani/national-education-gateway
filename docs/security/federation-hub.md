# Federation Hub and API Contract Governance

## Trust model

A federation partner is a machine identity bound to one active institution in the country deployment. Partner credentials are managed by PlatformAdministrator or CountryAdministrator and are returned only once at creation/rotation. Client secrets are stored using the ASP.NET Core password hasher; access tokens are random opaque bearer values whose SHA-256 hashes are stored. Tokens expire after 15 minutes. Suspending a partner or rotating its secret revokes all active tokens.

Federation requests require HTTPS, `Authorization: Bearer <access-token>`, and `X-NEG-Contract-Version: 1.0`. The authentication middleware validates token expiry/revocation, partner status, active institution status, and contract version. It binds the destination institution as the transaction-local tenant and sets `neg.tenant_id`; RLS scopes exchange and sharing-policy reads to that institution. Partner scopes are limited to `exchange:submit`, `exchange:read`, and `contracts:read`.

## Partner administration

- POST /api/v1/registry/federation/partners creates a partner and returns its client secret once.
- GET /api/v1/registry/federation/partners lists sanitized partner metadata.
- POST /api/v1/registry/federation/partners/{partnerId}/suspend suspends the partner and revokes active tokens.
- POST /api/v1/registry/federation/partners/{partnerId}/activate reactivates a partner only while its institution is active; previously revoked tokens remain revoked.
- POST /api/v1/registry/federation/partners/{partnerId}/rotate-secret rotates the client secret and revokes active tokens.
- POST /api/v1/federation/token exchanges client credentials for a 15-minute bearer token.

Partner administration routes require PlatformAdministrator or CountryAdministrator and inherit the privileged-account MFA gate. Store returned client secrets in a secret manager; never log or persist the plaintext value.

## Contract versioning

The current route and contract version is `1.0`. The `X-NEG-Contract-Version` header is mandatory on all federation endpoints, including token issuance. Unsupported or missing versions receive 426 Upgrade Required. Responses advertise `X-NEG-Contract-Version` and `X-NEG-Supported-Versions`.

Additive, backward-compatible fields may be added within a major version. Removing/renaming fields, changing semantics, or tightening a schema incompatibly requires a new major route and contract version. A supported major version receives at least 12 months notice before sunset. During a deprecation window, responses must include a `Deprecation` header, a `Sunset` date, and migration documentation. No version is currently deprecated.

The machine-readable contract is [federation-v1.yaml](../openapi/federation-v1.yaml). The contract catalog endpoint returns supported versions and payload schema metadata.

## Exchange workflow

1. A destination institution's administrator registers a federation partner and provisions the client secret to the remote system.
2. The partner requests a short-lived bearer token using client credentials.
3. The partner submits an exchange envelope containing source institution, data domain, purpose, classification, retention period, payload schema version, idempotency key, and payload.
4. The hub verifies the partner destination, source institution, contract version, payload schema, and exact active owner-approved data-sharing policy.
5. No matching policy results in denial and an audit event. A successful exchange stores the validated JSON payload, SHA-256 payload hash, policy ID, and idempotency key under RLS.
6. The destination retrieves the exchange by receipt ID. Retrieval rechecks that the sharing policy remains active and that the approved retention period has not elapsed.

The source institution must be different from the destination partner's institution. The destination institution is derived from the authenticated partner, never from an untrusted request field. The partner cannot submit data for another destination.

## Payload contracts

Payload schema version `1.0` supports:
- `student.transfer` / `student-transfer`: Confidential or Restricted classification; exactly four fields (`studentReference`, `sendingInstitutionCode`, `receivingInstitutionCode`, `transferEffectiveDate`). The student reference must be pseudonymous; direct names, national identifiers, dates of birth, and additional fields are rejected.
- `institution.profile` / `institution-registry-sync`: Public or Internal classification; exactly five bounded fields (`institutionCode`, `officialName`, `institutionTypeKey`, `administrativeUnitCode`, `status`). The institution code must match the authenticated source institution.

Payloads are limited to 1 MiB. Unsupported domains/purposes, unknown fields, schema-version mismatches, invalid institution codes, or classification mismatches are rejected. The hub does not accept arbitrary JSON documents.

## Sharing policy and retention

An exchange is accepted only when an active InstitutionToInstitution policy exactly matches owner/source, recipient/destination, data domain, purpose, classification ceiling, retention limit, and effective dates. The federation partner does not bypass NEG-017 approval. Revoking the policy prevents future submissions and retrieval of previously accepted payloads. Retention expiry returns 410 Gone; a separate controlled purge worker is required to physically delete expired payloads.

## Idempotency and audit

Each partner supplies a unique idempotency key. Replaying the same key and payload hash returns the original receipt; reusing the key with a different payload returns 409 Conflict. Exchange records and audit events are tenant-scoped by source/destination RLS. Exchange and audit rows are append-only for the runtime role. Data-sharing audit events record policy decisions and machine partner identity.

## Operational requirements and limitations

Use a dedicated PostgreSQL runtime role with NOSUPERUSER and NOBYPASSRLS. Enforce TLS at the ingress/reverse proxy and the token endpoint is rate-limited to 10 requests per minute per source IP. Do not expose client secrets, bearer tokens, or payloads in logs. The current implementation provides authenticated receipt and retrieval inside one country deployment; it does not implement cross-country network discovery, mTLS certificate enrollment, delivery retries to an external endpoint, or a retention purge worker. These remain separate operational/integration workstreams.
