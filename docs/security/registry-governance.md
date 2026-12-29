# Country and Ministry Registry Governance

## Country deployment identity

Each NEG deployment stores exactly one country profile in its own PostgreSQL database. The profile uses an ISO 3166-1 alpha-2 country code, official display name, and a valid IANA time-zone identifier. The database enforces the singleton row identifier and unique country code. The country code is initialized once and cannot be replaced through the API; a country change requires a separately governed deployment migration.

The registry does not call a shared cross-country service and does not introduce a global country database. Country-specific infrastructure, keys, identity stores, and records remain deployment-local.

## Ministry authorities

Each ministry authority has a stable UUID, unique uppercase code, official name, effective date range, and lifecycle status:

- `Active`: current authority.
- `Suspended`: temporarily inactive; may be reactivated.
- `Archived`: terminal state; cannot be reactivated.

Codes are normalized to uppercase before storage and have a unique database index. Effective end dates cannot precede effective start dates. Duplicate codes return a conflict response.

## Administrative access

All registry endpoints require an authenticated user in either the `PlatformAdministrator` or `CountryAdministrator` role. The privileged-role MFA middleware additionally requires MFA enrollment before the endpoint can be reached. Institutional membership roles do not grant country registry administration.

## Lifecycle and audit

Creating the country profile or ministry authority, and every ministry status transition, creates a registry audit event containing record type and ID, actor user ID, action, prior/new status, reason code, optional reason, correlation ID, and timestamp. Audit entries are written in the same database transaction as the registry mutation.

State transitions are explicit:
- Active → Suspended
- Suspended → Active
- Active or Suspended → Archived

Archived records are terminal. Suspension and archival require a non-empty reason of at most 256 characters. Invalid transitions return conflict. Optimistic concurrency tokens protect registry records from silent lost updates.

The audit endpoint is restricted to the same administrative roles and returns at most the 200 newest events. Operational retention and archival of audit events must follow each country's records-retention policy.

## API

- `GET /api/v1/registry/country`
- `PUT /api/v1/registry/country` — initialize once only.
- `GET /api/v1/registry/ministries` — optional `status` filter.
- `POST /api/v1/registry/ministries`
- `GET /api/v1/registry/ministries/{ministryId}`
- `POST /api/v1/registry/ministries/{ministryId}/suspend`
- `POST /api/v1/registry/ministries/{ministryId}/activate`
- `POST /api/v1/registry/ministries/{ministryId}/archive`
- `GET /api/v1/registry/audit` — optional `recordType` and `recordId` filters.

All writes are authenticated, role-gated, validated server-side, and audited. The registry does not accept caller-supplied actor IDs or status values.
