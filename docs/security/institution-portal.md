# Institution portal access boundary

The institution portal summary is exposed at `GET /api/v1/portal/institutions/{code}/summary` and requires an authenticated application session.

The endpoint resolves a normalized institution code against the national reference registry, verifies that the institution is currently active and within its effective dates, then starts a database transaction and sets the transaction-local `neg.tenant_id` to that institution's immutable identifier. Only after the tenant scope is established does it read `InstitutionMemberships`, which is protected by PostgreSQL `ENABLE ROW LEVEL SECURITY` and `FORCE ROW LEVEL SECURITY`.

A caller must have an active membership for the selected institution, with a valid start date and no expired membership. A missing or inactive membership returns `404` so the endpoint does not disclose whether an institution code exists to an unrelated user. The response contains only the institution's registry identity, the caller's own membership clearance, and an aggregate active-membership count. It deliberately excludes learner, staff, academic, financial, and other operational records.

The transaction-local setting is scoped to the request transaction and is not retained by a pooled database connection. Every future institution operation must continue to use the tenant middleware and the relevant resource/action permission policy; the summary endpoint is not an authorization substitute for other modules.

## Ministry authority boundary

The ministry workspace uses a separate `MinistryMemberships` relation; institution memberships and institution roles do not imply ministry access. Every ministry membership read/write is executed inside a transaction after setting the transaction-local `neg.ministry_id`. PostgreSQL enables and forces row-level security on the relation, with both `USING` and `WITH CHECK` predicates bound to that authority identifier. The ministry portal resolves the public registry record first, then verifies an active, date-valid membership inside the scoped transaction. Unknown authorities and non-members receive the same `404` response.

Only users holding the national `PlatformAdministrator` or `CountryAdministrator` role can provision ministry memberships. Provisioning is audited as a `MinistryMembership` registry event. Ministry roles are constrained to viewer, data steward, and administrator; they do not grant institution-level permissions or direct access to learner/staff records. Institution totals are registry aggregates only.
