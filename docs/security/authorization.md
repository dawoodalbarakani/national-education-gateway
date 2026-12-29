# Institution-Scoped Authorization

## Authorization contract

NEG authorization is deny-by-default. An allow decision requires all of the following:

1. An authenticated principal with a valid GUID subject.
2. At least one active, unexpired membership for the exact institution in the current country deployment. Users may hold multiple memberships in the same institution, each with its own department and clearance scope.
3. A trusted resource context created by server-side domain code after loading the resource.
4. A matching role permission.
5. All applicable attribute constraints to pass.

A global ASP.NET Identity role is not sufficient to authorize access to institutional resources.

## RBAC permission keys

Permissions use the exact format `{resource}:{action}:{scope}`:

- `documents:read:own` — read resources owned by the current user.
- `documents:read:any` — read any document in the member's institution and permitted attribute scope.
- `documents:update:any` — update any document in the member's institution and permitted attribute scope.

Role grants and role assignments are institution-scoped. A permission grant from another institution cannot satisfy the decision query. Composite foreign keys on membership-role and role-permission relations prevent assignments from crossing institution boundaries at the database layer.

For an owned resource, an `:own` grant is sufficient; an `:any` grant also covers owned resources. A non-owned resource requires `:any`.

## ABAC constraints

The evaluator applies these attributes after confirming membership:

- **Department:** if a membership is restricted to a department, the resource must carry the exact same department identifier.
- **Classification:** resource classification must be between 0 and 4 and cannot exceed the membership clearance level.
- **Ownership:** determines whether the `:own` or `:any` permission is required.
- **Institution:** resource institution must match the active membership institution exactly.

Institution IDs are opaque identifiers in this delivery. The educational institution registry and its referential integration are delivered by NEG-013; the membership lifecycle and administration workflows are extended by NEG-009.

## Trusted resource context

Use `IAuthorizationService.AuthorizeAsync(principal, resourceContext, requirement)` with an `InstitutionAuthorizationResource` created by trusted server-side code. Do not construct owner, department, classification, or institution attributes directly from untrusted request-body fields. Load the resource first, derive its authoritative attributes, and then evaluate authorization. If the typed resource context or requirement is missing, the typed authorization handler does not succeed.

## Auditing

Every evaluation by the authorization service persists an `AuthorizationDecisionAudit` record containing:

- User and institution identifiers where available.
- Resource type and identifier, action, and requested permission key.
- Allow/deny result and a stable reason code.
- Correlation identifier and evaluation timestamp.

Audit records do not contain credentials, tokens, or external identity claims. Decision writes are part of the authorization path: if the audit write fails, the request must fail closed rather than silently authorize.

Stable reason codes currently include `unauthenticated`, `invalid_authorization_context`, `no_active_institution_membership`, `department_scope_mismatch`, `insufficient_clearance`, `permission_not_granted`, and `permission_granted`.

## Operational notes

- Keep institution role and permission administration behind privileged, separately authorized workflows.
- Do not expose a client API that accepts arbitrary permission grants or trusted resource attributes.
- Review authorization audit retention and access policy under the country deployment's data-governance rules.
- Membership lifecycle and scoped administration are documented in [institutional memberships](institutional-memberships.md). Canonical institution registry foreign keys and administrative role-management endpoints remain in their dedicated issues.


## Tenant context propagation

Institution-scoped HTTP requests also pass through the [trusted tenant-context boundary](tenant-context-isolation.md): the authenticated user's active membership binds a request-scoped institution context; route/header spoofing cannot override it, and tenant-scoped persistence writes fail closed when the context is absent or mismatched.
