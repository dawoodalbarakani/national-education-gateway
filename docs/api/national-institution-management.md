# National institution management search

The national administration search endpoint is:

`GET /api/v1/admin/institutions/search`

It is restricted to authenticated users in the `PlatformAdministrator` or
`CountryAdministrator` roles.

## Query parameters

| Parameter | Meaning |
| --- | --- |
| `query` | Optional text match against registry code, official name, display name, or owner name (maximum 120 characters). |
| `institutionTypeId` | Optional institution type filter. |
| `ministryAuthorityId` | Optional supervising ministry filter. |
| `administrativeUnitId` | Optional administrative area / hierarchy unit filter. |
| `status` | Optional `RegistryStatus` enum filter. |
| `page` | 1-based page number; defaults to 1. |
| `pageSize` | Number of results; defaults to 25 and is capped at 100. |

Example:

```http
GET /api/v1/admin/institutions/search?query=school&administrativeUnitId=00000000-0000-0000-0000-000000000000&status=Active&page=1&pageSize=25
```

The response contains `page`, `pageSize`, `totalCount`, `totalPages`, and
`items`. Results are ordered by institution code and stable identifier.

Only national registry metadata is returned. The endpoint does not read or
return tenant-owned operational data, learner or staff records, institutional
memberships, connector credentials, or import payloads. Institution detail,
draft updates, lifecycle transitions, and audit history remain governed by
the existing registry endpoints and their authorization requirements.

Invalid pagination or an overlong search term returns HTTP 400.

## Administrative hierarchy audit history

National administrators can retrieve the bounded, read-only audit history for an administrative hierarchy unit:

- `GET /api/v1/admin/administrative/units/{unitId}/audit?limit=50`
- Access is restricted to `PlatformAdministrator` and `CountryAdministrator`.
- `limit` defaults to 50 and must be between 1 and 100.
- The response contains registry metadata only: action, actor identifier, status and parent changes, reason, correlation identifier, and timestamp.
- The endpoint verifies that the referenced administrative unit exists and returns no tenant operational data.
- The national hierarchy workspace exposes this history through the unit registry's **سجل التدقيق** action. It is read-only and reports authorization or retrieval failures without weakening server-side access controls.

## National registry audit explorer

National administrators can search a bounded, read-only timeline across national registry audit events:

`GET /api/v1/admin/audit/registry`

Access is restricted server-side to authenticated users in the
`PlatformAdministrator` or `CountryAdministrator` roles. Anonymous requests
are rejected with HTTP 401 and authenticated users without either role are
rejected with HTTP 403.

### Query parameters

| Parameter | Meaning |
| --- | --- |
| `recordType` | Optional exact record type: `EducationalInstitution`, `MinistryAuthority`, `AdministrativeUnit`, or `CountryDeploymentProfile`. |
| `action` | Optional exact action filter; surrounding whitespace is trimmed and values longer than 64 characters are rejected. |
| `from` | Optional inclusive lower bound for `OccurredAt` (ISO 8601 date/time). |
| `to` | Optional inclusive upper bound for `OccurredAt` (ISO 8601 date/time). |
| `limit` | Page size; defaults to 50 and must be between 1 and 100. |
| `cursor` | Opaque continuation cursor returned by the preceding response's `nextCursor`. Omit it for the first page. |

Example:

```http
GET /api/v1/admin/audit/registry?recordType=EducationalInstitution&from=2026-01-01T00:00:00Z&limit=50
```

The response contains `count`, `limit`, `hasMore`, `nextCursor`, and
`items`. Items are ordered newest first by `OccurredAt`, with the event
identifier as a deterministic tie-breaker. When `hasMore` is true,
`nextCursor` identifies the last item in the current page; pass it unchanged
as `cursor` to retrieve the next page. A missing cursor on the final page
means there are no further results.

The cursor is an opaque, URL-safe encoded timestamp and event identifier. It
is a continuation token, not an authorization token; every request is
independently authenticated and authorized. Invalid cursors, limits outside
1–100, unsupported record types, and reversed date ranges return HTTP 400.

The explorer returns registry audit metadata only. It does not expose
institutional operational data, learner or staff records, connector
credentials, import payloads, or tenant-owned records. The endpoint is
read-only and does not alter registry state. Audit visibility remains
governed by the national administrator roles regardless of the filters or
cursor supplied.
