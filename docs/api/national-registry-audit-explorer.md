# National registry audit explorer API

## Endpoint

`GET /api/v1/admin/audit/registry`

Requires an authenticated `PlatformAdministrator` or `CountryAdministrator`. Privileged-role MFA enforcement remains in effect.

## Query parameters

| Parameter | Required | Contract |
| --- | --- | --- |
| `recordType` | No | One of `EducationalInstitution`, `MinistryAuthority`, `AdministrativeUnit`, `CountryDeploymentProfile`. |
| `action` | No | Exact action name, trimmed, maximum 64 characters. |
| `from` | No | Inclusive ISO 8601 timestamp. |
| `to` | No | Inclusive ISO 8601 timestamp; must not precede `from`. |
| `limit` | No | Page size, default 50, range 1–100. |
| `cursor` | No | Opaque cursor returned by the previous page. Omit for the newest page. |

## Response

The response includes `count` (number of items in this page), `limit`, `hasMore`, `nextCursor`, and `items`. Each item contains registry audit metadata only.

When `hasMore` is true, send `nextCursor` as the `cursor` query parameter to retrieve the next older page. Preserve all filters and the page size across requests. A cursor is tied to the last returned event's timestamp and ID, so events sharing a timestamp remain deterministically ordered. When filters change, restart without a cursor.

## Errors

- `400 invalid_audit_limit`: limit is outside 1–100.
- `400 invalid_audit_date_range`: `from` is later than `to`.
- `400 unsupported_registry_record_type`: record type is not allow-listed.
- `400 invalid_audit_action`: action exceeds 64 characters.
- `400 invalid_audit_cursor`: cursor is malformed.
- `401`: caller is not authenticated.
- `403`: caller lacks the required national administration role or MFA enrollment.

## Security and operational boundaries

The endpoint is read-only and uses no-tracking queries. It returns national registry audit metadata and does not query institutional operational tables, learner/staff records, connector credentials, or import payloads. The page size is bounded; cursor pagination avoids unbounded offset scans. Audit retention and archival remain governed by the country's records-retention policy.
