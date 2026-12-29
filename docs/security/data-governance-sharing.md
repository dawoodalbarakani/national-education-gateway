# Data Governance and Inter-Institution Sharing

## Default-deny principle

Institutional data remains owned by the institution that produced it. A recipient receives no access merely because it belongs to the same country deployment, shares a ministry authority, or has an active institutional membership. Every sharing evaluation defaults to deny unless an active, approved policy matches the owner, recipient/scope, data domain, purpose, classification ceiling, retention limit, and effective dates.

## Classification and purpose limitation

Data classifications are ordered from least to most sensitive:
- Public
- Internal
- Confidential
- Restricted

An approved policy defines the maximum classification it covers. A request above that ceiling is denied. Policies bind to an exact normalized data-domain key and an exact purpose key; a grant for one purpose cannot be reused for another. Retention is expressed in days and the requested period cannot exceed the approved limit (1–3650 days).

## Institution-to-institution sharing

The requesting institution is the recipient. The data owner must be a different, active, currently effective institution. A request is created in PendingApproval and cannot be used to share data until an authorized member of the owner institution approves it. Approval creates the enforceable policy and records the approver, time, classification ceiling, purpose, domain, and retention limit. The owner may deny a request or revoke an active policy. Revoked policies immediately stop matching evaluations.

Required institutional permission keys:
- data-sharing:request:any
- data-sharing:read:any
- data-sharing:approve:any
- data-sharing:deny:any
- data-sharing:revoke:any
- data-sharing:evaluate:any

The permission is evaluated within the current institution tenant and subject to the user's active membership, clearance, role assignments, and tenant context. The owner institution controls approval and revocation; a recipient cannot create or revoke the owner's policy.

## National aggregation

National aggregation is a distinct scope, not a general-purpose sharing bypass. Only data domains beginning with national-aggregate. are eligible. Purposes are limited to national-reporting or quality-assurance. The classification must be Public or Internal, and every approved policy and evaluation must specify an aggregation group size of at least 10. Confidential or Restricted records and small-group outputs are rejected. The institution remains the data owner and must explicitly approve the aggregation policy.

## Evaluation and enforcement

POST /api/v1/institutions/{institutionId}/data-sharing/evaluate evaluates a proposed use and returns an explicit allow/deny decision and reason code. It does not itself export or disclose records. Data retrieval, reporting, or export features must call this decision service before releasing data and must honor the exact purpose and retention constraints returned by the policy. No matching policy, inactive owner, expired policy, wrong recipient, different purpose/domain, excessive classification/retention, or insufficient aggregation size results in denial.

## Requests, decisions, and audit

- POST /api/v1/institutions/{institutionId}/data-sharing/requests creates a pending request.
- GET /api/v1/institutions/{institutionId}/data-sharing/requests lists requests visible to the owner or recipient institution.
- POST /api/v1/institutions/{institutionId}/data-sharing/requests/{requestId}/approve approves at the owner institution.
- POST /api/v1/institutions/{institutionId}/data-sharing/requests/{requestId}/deny denies at the owner institution.
- POST /api/v1/institutions/{institutionId}/data-sharing/policies/{policyId}/revoke revokes an owner-controlled policy.

Requests and policies are versioned. Every request, approval, denial, evaluation, and revocation is written to DataSharingAuditEvents with actor, owner, recipient, scope, reason, correlation ID, and timestamp. Audit events are append-only at the RLS layer: the runtime role has tenant-scoped SELECT and INSERT policies but no UPDATE or DELETE policy.

## Tenant isolation

InstitutionDataSharingPolicies are visible to the owner and recipient, but only the owner may write them. DataSharingRequests and DataSharingAuditEvents are visible to the owner and recipient tenants. Their RLS policies use the transaction-local neg.tenant_id established by the trusted tenant middleware. Persistence write guards independently ensure that the current tenant is the owner or recipient as appropriate.

## Migration and limitations

Migration 20261229090000_AddDataGovernanceAndSharingPolicies creates policy, request, and audit tables, integrity constraints, foreign keys, indexes, and RLS policies. This feature establishes enforceable policy decisions and governance metadata; it does not yet implement a student-record export pipeline or a national aggregation engine. Those consumers must integrate the evaluation endpoint before sharing any data.


## Federation Hub integration

The [Federation Hub](federation-hub.md) provides machine-to-machine exchange for a limited set of versioned payload contracts. It evaluates the same owner-approved institution-to-institution policies before accepting or releasing a payload; it does not bypass the default-deny governance model.
