# Educational Institution Registry Governance

## Country-local registry

Institution profiles and institution-type definitions are stored in the country deployment's own PostgreSQL database. Institution identifiers are unique within that national registry. No global cross-country institution database is introduced.

## Institution types and identity

Country administrators configure institution types using a unique normalized key and official name. Each institution receives a stable UUID and an immutable uppercase registry code that is unique across the country deployment. Official and display names are stored separately so public presentation can change without replacing the legal identity.

## Ownership, authority, and location

Each institution profile records:
- A configured institution type (for example, school, university, college, or vocational institution).
- An ownership classification: public, private, non-profit, community, or other.
- The owner/legal operator name.
- A required supervising ministry authority from the country ministry registry.
- An optional administrative unit from the country's configured regional hierarchy.

The referenced ministry and administrative unit must exist and be active at creation or update time. Restrictive foreign keys prevent deletion of reference records while they are in use. Institution records do not own or merge the ministry or administrative-unit records.

## Lifecycle and change control

New institutions are created as Active. The lifecycle supports:
- Active → Suspended
- Suspended → Active
- Active or Suspended → Archived (retired)

Archived institutions are terminal and cannot be reactivated or edited. Registry codes are immutable. Profile updates require a reason and preserve the institution UUID/code. Suspension, reactivation, and retirement require a reason. Optimistic concurrency tokens prevent silent overwrites.

Create, update, and lifecycle changes append an audit event in the same database transaction. Events include the institution record ID, actor, action, previous/new status where applicable, reason code, optional reason, correlation ID, and timestamp.

## Authorization

Institution registry endpoints require an authenticated `PlatformAdministrator` or `CountryAdministrator`. The platform's privileged-account MFA enrollment gate is enforced before these endpoints execute. Institution membership roles do not grant national registry administration.

## API

- `GET /api/v1/registry/institutions/types`
- `POST /api/v1/registry/institutions/types`
- `GET /api/v1/registry/institutions` — optional type, ministry, administrative unit, and status filters.
- `POST /api/v1/registry/institutions`
- `GET /api/v1/registry/institutions/{institutionId}`
- `PUT /api/v1/registry/institutions/{institutionId}` — reason required; registry code is immutable.
- `POST /api/v1/registry/institutions/{institutionId}/suspend`
- `POST /api/v1/registry/institutions/{institutionId}/activate`
- `POST /api/v1/registry/institutions/{institutionId}/retire`

All write inputs are validated server-side. Callers cannot set registry status, actor identity, or institution UUID. Duplicate codes return conflict; invalid references return validation errors; inactive authorities or locations return conflict.
