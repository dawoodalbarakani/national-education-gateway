# Country and registry governance

## Country deployment identity

Each NEG deployment stores exactly one country profile in its own PostgreSQL database. The profile uses an ISO 3166-1 alpha-2 country code, official display name, and a valid IANA time-zone identifier. The database enforces the singleton row identifier and unique country code. The country code is initialized once and cannot be replaced through the API; a country change requires a separately governed deployment migration.

The registry does not call a shared cross-country service and does not introduce a global country database. Country-specific infrastructure, keys, identity stores, and records remain deployment-local.

## Administrative access

National registry and lifecycle endpoints require an authenticated user in either the `PlatformAdministrator` or `CountryAdministrator` role. Privileged-role MFA middleware additionally requires MFA enrollment before the endpoint can be reached. Institutional membership roles do not grant country registry administration.

## Organization lifecycle

Ministry authorities and educational institutions use the same explicit lifecycle workflow. The server is authoritative for allowed transitions:

| Current state | Allowed action | Result |
| --- | --- | --- |
| Draft | `submit` | PendingApproval |
| PendingApproval | `approve` | Approved |
| Approved or Suspended | `activate` | Active |
| Active | `suspend` | Suspended |
| Active or Suspended | `merge` | Merged |
| Draft, PendingApproval, Approved, Active or Suspended | `close` | Closed |

Merged and Closed are terminal. Merge requires a distinct, currently active and effective target record of the same organization type. The source record is marked Merged and records the target identifier; the target is not modified by the merge request.

Every lifecycle request requires a non-empty reason of at most 256 characters. Invalid transitions and invalid merge targets return HTTP 409; malformed requests return HTTP 400. Optimistic concurrency protects records from silent lost updates.

## Audit and transactionality

Each creation or lifecycle transition writes a registry audit event in the same database transaction as the registry mutation. Events include record type and ID, actor user ID, action, prior/new status, reason code, reason, optional related record ID, correlation ID and timestamp. Actor identity and status are derived by the server; clients cannot supply either field.

The national institution audit endpoint is restricted to the same administrative roles and returns at most 100 newest events for one institution. The general registry audit endpoint supports record type and record ID filters. Operational retention and archival must follow each country's records-retention policy.

## Administrative hierarchy

Administrative unit types are ordered and parent-type constrained. Root units must be level one and cannot have a parent. Child units must reference an active unit of the immediately preceding type. Reparenting validates parent type, active status and cycles; every move requires a reason and is audited. Administrative hierarchy records remain country-deployment reference data and do not create institutional tenants.

## API

- `GET /api/v1/registry/country`
- `PUT /api/v1/registry/country` — initialize once only.
- `GET /api/v1/registry/ministries`
- `POST /api/v1/registry/ministries`
- `GET /api/v1/registry/administrative/tree`
- `POST /api/v1/registry/administrative/types`
- `POST /api/v1/registry/administrative/units`
- `POST /api/v1/registry/administrative/units/{unitId}/move`
- `POST /api/v1/registry/lifecycle/ministries/{organizationId}`
- `POST /api/v1/registry/lifecycle/institutions/{organizationId}`
- `GET /api/v1/registry/audit`
- `GET /api/v1/admin/institutions/search`
- `GET /api/v1/admin/institutions/{institutionId}/audit`
- `GET /api/v1/admin/administrative/units/{unitId}/audit` — bounded read-only history for administrative hierarchy changes.

All writes are authenticated, role-gated, validated server-side and audited. Institutional tenant data and operational records are not exposed through national registry endpoints.

## National registry audit explorer

The national administration portal exposes a consolidated, read-only registry audit timeline:

- `GET /api/v1/admin/audit/registry`
- Access is restricted server-side to `PlatformAdministrator` and `CountryAdministrator`.
- Optional filters: `recordType`, `action`, `from`, and `to` (ISO 8601 timestamps).
- Supported record types are explicitly allow-listed: educational institutions, ministry authorities, administrative units, and the country deployment profile.
- Results are ordered newest first and use cursor pagination: 50 events by default, maximum 100 per page.
- The response includes `hasMore` and an opaque `nextCursor`; pass that value as `cursor` to retrieve the next older page. The cursor is bound to the last event's timestamp and ID, preserving stable ordering when timestamps collide.
- Keep the same filters and page size when following a cursor. Start a new query without a cursor when filters change.
- Invalid limits, unsupported record types, oversized action filters, reversed date ranges, and malformed cursors return HTTP 400.
- The response contains registry audit metadata only. It does not query institutional operational tables, learner/staff records, connector credentials, or import payloads.
- The endpoint is intended for national oversight and incident traceability; it is read-only and does not alter audit records.
