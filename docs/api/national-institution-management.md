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
