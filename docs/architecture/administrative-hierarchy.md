# Configurable Regional Administrative Hierarchy

## Deployment and country boundary

Regional administrative data is stored only in the PostgreSQL database of its country deployment. It is not a global or shared cross-country directory. The hierarchy is independent of education institutions and does not create institution tenants or physical federation nodes.

## Configurable administrative levels

An administrator defines an ordered hierarchy of administrative unit types. Each type has:
- Stable UUID and unique uppercase key.
- Display name.
- Positive level order (1–16).
- Optional parent type.

A root type has level 1 and no parent type. A child type must reference a parent type at exactly the preceding level. Multiple type definitions may exist at the same level, allowing parallel administrative structures; each type key remains unique. Examples include Region → Governorate → District, or Governorate → District → Subdistrict. The system does not hardcode country-specific names or assume that every country has the same number of levels.

## Administrative units

Every unit references one configured type, has a normalized code, name, validity dates, status, and stable UUID. A unit of a root type has no parent. A unit of a child type must reference an active unit of the configured parent type. Codes are unique within a type. The database enforces the parent identifier/type pair, effective-date validity, and restrictive deletion semantics.

Units can be reparented only to an active unit of the exact configured parent type. The service rejects missing or mismatched parents, unchanged parent assignments, and hierarchy cycles. The move is optimistic-concurrency protected.

## Authorization and audit

Type and unit management endpoints require `PlatformAdministrator` or `CountryAdministrator`; the existing privileged-account MFA gate applies before these routes. Institution roles do not confer national administrative authority.

Creation and reparenting operations write append-only registry audit events in the same transaction as the mutation. Move events capture the old and new parent IDs, actor, reason code, reason, correlation ID, and timestamp. Audit records are available through the restricted registry audit endpoint.

## API

- `GET /api/v1/registry/administrative/types`
- `POST /api/v1/registry/administrative/types`
- `GET /api/v1/registry/administrative/units` — optional `typeId`, `parentId`, and `status` filters.
- `POST /api/v1/registry/administrative/units`
- `GET /api/v1/registry/administrative/units/{unitId}`
- `POST /api/v1/registry/administrative/units/{unitId}/move`
- `GET /api/v1/registry/administrative/tree` — returns ordered type definitions and units in a normalized hierarchy projection.

The API accepts no caller-supplied actor identity or lifecycle state on create. Type keys and unit codes are normalized server-side. All writes are validated and audited.
