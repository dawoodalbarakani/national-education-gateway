# National administration dashboard summary

**Endpoint:** `GET /api/v1/admin/dashboard/summary`  
**API version:** `v1`  
**Authorization:** authenticated users in either `PlatformAdministrator` or `CountryAdministrator`; administrative sessions must satisfy the platform MFA requirement.

## Response

The endpoint returns:

- `generatedAt`: UTC timestamp for the aggregate snapshot.
- `countryProfileConfigured`: whether the deployment has a country profile.
- `ministries`: total and active ministry registry records.
- `administrativeUnits`: total and active administrative hierarchy records.
- `educationalInstitutions`: total and active national institution registry records.
- `recentRegistryChanges`: number of registry audit events in the preceding seven days.

## Data boundary

This endpoint returns counts and deployment configuration only. It does not return institution-level operational records, learner or staff data, import payloads, connector credentials, or institution membership information. Tenant-owned data remains subject to institution-scoped authorization and row-level security; it is intentionally excluded from this national aggregate.

## Failure behavior

- `401`: no authenticated session.
- `403`: authenticated account lacks a national administration role, or required administrative MFA enrollment is incomplete.

The endpoint is read-only and performs no state transitions.
