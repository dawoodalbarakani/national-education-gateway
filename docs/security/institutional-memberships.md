# Institutional Membership Lifecycle

## Scope model

A user may hold multiple memberships in the same institution, including separate department-scoped memberships. Each membership is bound to exactly one institution and one user, and may carry:

- Optional department scope; null means institution-wide within that institution.
- Classification clearance from 0 through 4.
- A validity start time and optional expiry time.
- One or more institution-scoped roles through the MembershipRoles relation.

The institution identifier is an opaque country-deployment-local reference until NEG-013 connects it to the canonical institution registry.

## Lifecycle

New memberships are created in Pending state and do not authorize access. Supported transitions:

- Pending to Active — activate after approval.
- Active to Suspended — temporarily disable access.
- Suspended to Active — reactivate after review.
- Pending, Active, or Suspended to Revoked — permanently end the affiliation.

Revoked is terminal. A new affiliation after revocation must be created as a new membership record. No membership delete endpoint is provided.

Even an Active membership cannot authorize before ValidFrom or at/after ExpiresAt. Suspended, revoked, pending, future-valid, and expired memberships are denied by the NEG-008 authorization evaluator.

Suspension and revocation require a reason. Self-creation, self-activation, self-suspension, and self-revocation are prohibited.

## API

All endpoints require an authenticated local or linked external session and an institution-scoped permission.

- POST /api/v1/institutions/{institutionId}/memberships — create a pending membership.
- GET /api/v1/institutions/{institutionId}/memberships — list only memberships the caller is authorized to read.
- GET /api/v1/institutions/{institutionId}/memberships/{membershipId} — read one membership within the institution.
- POST /api/v1/institutions/{institutionId}/memberships/{membershipId}/activate
- POST /api/v1/institutions/{institutionId}/memberships/{membershipId}/suspend
- POST /api/v1/institutions/{institutionId}/memberships/{membershipId}/revoke

The management permissions are memberships:create:any, memberships:read:any, memberships:activate:any, memberships:suspend:any, and memberships:revoke:any. The NEG-008 authorization evaluator also applies the caller's institution, department, and clearance scope to the target membership.

Every lookup and update includes both InstitutionId and MembershipId; cross-institution identifiers are treated as not found. Membership creation requires an existing target user. Duplicate non-revoked memberships for the same user, institution, and department scope are rejected.

## Lifecycle history

Creation and each successful status transition append an InstitutionMembershipLifecycleEvent with the actor, previous and new status, event type, reason code, optional reason, correlation identifier, and timestamp. Membership state changes and their event record are saved in one database transaction. The application does not update or delete lifecycle events.

## Bootstrap and operations

There is deliberately no public global-administrator or first-user bootstrap endpoint. Before enabling membership administration in a new institution, an authorized initial institution administrator membership, role assignment, and permission grants must be provisioned through a controlled deployment bootstrap procedure with audited operator access. The bootstrap procedure must never accept a request from an unauthenticated public caller.

Review lifecycle history under the country deployment's retention and access-control policy. A suspended or revoked membership should not have its prior events erased.
