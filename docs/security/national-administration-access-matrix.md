# National administration read API authorization matrix

## Purpose

This matrix is the release-level authorization contract for the national administration read surface. It verifies the complete request boundary against the real PostgreSQL-backed API, rather than relying only on endpoint unit tests.

## Protected read surface

| API | Resource behavior after authorization |
|---|---|
| `GET /api/v1/admin/dashboard/summary` | Aggregate national registry summary |
| `GET /api/v1/admin/institutions/search` | Bounded national institution registry search |
| `GET /api/v1/admin/institutions/{id}/audit` | Institution audit history; 404 when the record is absent |
| `GET /api/v1/admin/ministries/{id}/audit` | Ministry audit history; 404 when the record is absent |
| `GET /api/v1/admin/administrative/units/{id}/audit` | Administrative unit audit history; 404 when the record is absent |
| `GET /api/v1/admin/country/audit` | Country deployment profile audit; 404 when the profile is not initialized |
| `GET /api/v1/admin/audit/registry` | Filtered, cursor-paginated registry audit explorer |
| `GET /api/v1/admin/registry/integrity` | Aggregate, read-only registry integrity findings |

## Principal and expected outcome matrix

| Principal state | Expected result |
|---|---|
| Anonymous | `401 Unauthorized` for every protected endpoint |
| Authenticated user without a national administrator role | `403 Forbidden` for every protected endpoint |
| `PlatformAdministrator`, authenticated with username/password and authenticator MFA | Authorization succeeds; resource response is `200` or resource-dependent `404` |
| `CountryAdministrator`, authenticated with username/password and authenticator MFA | Authorization succeeds; resource response is `200` or resource-dependent `404` |

A resource-dependent `404` is not an authorization denial. The test matrix uses absent resource identifiers for audit-history routes and therefore accepts `404` only after confirming the request has passed the authentication and role boundary. It does not accept `401` or `403` for either administrator role.

## Verification

The integration matrix is implemented in:

- `tests/backend/Neg.Api.Tests/NationalAdministrationReadAuthorizationMatrixTests.cs`

It runs in the PostgreSQL integration-test collection and exercises the actual login, authenticator enrollment, MFA challenge, authorization middleware, endpoint routing, and persistence-backed handlers.

The matrix complements endpoint-specific tests for query validation, cursor continuity, audit content, registry integrity, and lifecycle behavior. It does not replace institution-scoped RBAC/ABAC or PostgreSQL row-level-security tests; those remain independently required.

## Security boundary

- National administration access is role-gated server-side; hiding a navigation item is not authorization.
- Tenant identifiers and client-provided context must never grant national or institutional access.
- Institution operational data remains outside national aggregate summaries.
- Audit APIs remain read-only and bounded.
- Missing resources must not be converted into authorization success for an unprivileged principal.
