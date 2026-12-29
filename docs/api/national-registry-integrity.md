# National registry integrity report

## Endpoint

`GET /api/v1/admin/registry/integrity`

The endpoint is available only to authenticated users in the `PlatformAdministrator` or `CountryAdministrator` roles. It returns aggregate finding counts and a UTC generation timestamp; it does not return institution names, identifiers, learner or staff data, tenant operational data, connector credentials, or import payloads.

## Checks

| Check key | Meaning |
| --- | --- |
| `institution_missing_ministry` | Institution references no existing ministry authority. |
| `institution_invalid_validity` | Institution validity end precedes its start. |
| `institution_self_merge` | Institution is merged into itself. |
| `ministry_invalid_validity` | Ministry validity end precedes its start. |
| `ministry_self_merge` | Ministry is merged into itself. |
| `administrative_unit_missing_parent` | Non-root administrative unit references a missing parent. |
| `administrative_unit_invalid_validity` | Administrative unit validity end precedes its start. |
| `administrative_unit_parent_type_mismatch` | Unit's stored parent type differs from its type definition. |

## Operational and security boundaries

- Read-only queries use no-tracking or aggregate database operations and do not mutate registry data.
- Findings are aggregate counts, not remediation instructions; administrators must investigate through the relevant registry workspaces and audit history.
- The report evaluates current database consistency only. It is not a historical compliance attestation and does not replace database constraints, authorization, tenant isolation, or audit controls.
- The query scope is limited to national registry metadata. Tenant-owned operational tables are not queried.
- The response contains a stable check-key contract suitable for dashboard presentation; new checks may be added without changing existing keys.
