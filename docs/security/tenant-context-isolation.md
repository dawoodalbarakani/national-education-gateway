# Institution Tenant Context and Isolation

## Trust boundary

Institution-scoped API routes use the route's institution identifier only as a tenant-selection request. It is not proof of access. The tenant middleware runs after authentication, reads the route value (never an untrusted tenant header), and verifies that the institution itself is active and currently effective, then resolves an active, non-expired membership for the authenticated user and exact institution. If no matching membership exists, the request fails with 404 before the application endpoint runs.

The middleware binds a request-scoped tenant context containing the authenticated user ID and institution ID. The context cannot be rebound to a different tenant during the request. Client-supplied X-Institution-Id headers and query/body tenant identifiers do not establish or override the context.

## Propagation

- API boundary: middleware resolves tenant context from authenticated identity, route selection, and active membership.
- Application boundary: InstitutionMembershipService verifies that the route institution and authenticated actor match the resolved context before reading or mutating tenant data.
- Authorization boundary: InstitutionAuthorizationService denies decisions when the resource institution does not match the resolved tenant context and records the denial against the caller's tenant.
- Persistence boundary: NegDbContext rejects HTTP-request writes to tenant-scoped membership, role, permission, lifecycle-event, and authorization-audit records unless a tenant context is resolved. It also rejects writes whose InstitutionId differs from the resolved tenant.

Application queries continue to include explicit institution predicates. Composite foreign keys already enforce that membership-role and role-permission assignments remain within the same institution. The persistence write guard provides a second boundary rather than replacing query scoping or authorization.

## Failure behavior

- Missing or malformed institution route identifiers fail closed.
- Unauthenticated requests continue to authentication and are rejected by endpoint authorization.
- Missing, pending, suspended, revoked, or expired membership cannot establish tenant context and receives 404.
- A tenant context mismatch is denied; it cannot be repaired by supplying a different header.
- Missing tenant context or a cross-tenant write in an HTTP request raises an authorization failure and prevents persistence.
- Audit persistence remains fail-closed: a failed authorization audit write does not produce an allow result.

## API behavior

The existing institution membership endpoints retain their route shape:
- /api/v1/institutions/{institutionId}/memberships
- /api/v1/institutions/{institutionId}/memberships/{membershipId}

The institutionId route segment is the tenant selector. No X-Institution-Id header is supported as a source of authority.

## Operations

The tenant context is scoped to one HTTP request and is not stored in static state or shared between requests. Non-HTTP background processing must use an explicitly tenant-scoped execution context before writing institution-scoped data. Country deployments remain isolated by their independent database and secrets.


## Database row-level security

For PostgreSQL-backed tenant routes, the middleware also sets the transaction-local neg.tenant_id setting before membership resolution. The same request transaction carries that setting through authorization and persistence, and PostgreSQL RLS policies provide a second tenant boundary. See [PostgreSQL RLS operations](postgresql-row-level-security.md).
