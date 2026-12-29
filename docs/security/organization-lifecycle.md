# Organization Lifecycle Management

## Scope and isolation

This workflow governs ministry authorities and educational institutions inside one country deployment. It does not create a global organization directory and does not alter the logical autonomy of education institutions. Registry records stay in the country deployment's database.

## Lifecycle states

- Draft: created but not yet submitted for approval.
- PendingApproval: submitted and awaiting an authorized decision.
- Approved: approved, but not yet operational.
- Active: approved and operating.
- Suspended: temporarily not authorized to operate; may be reactivated.
- Merged: consolidated into another active entity of the same registry type; the target identifier is retained.
- Closed: permanently closed; cannot be reactivated.
- Archived: legacy terminal state retained for compatibility with the existing retire/archive API.

New ministry and educational institution records are created as Draft. The normal path is Draft → PendingApproval → Approved → Active. Active entities may be suspended and reactivated, merged into another active entity of the same type, or closed. Draft, PendingApproval, and Approved entities may also be closed. Merged and Closed entities are terminal.

## Policy and validation

Lifecycle commands require PlatformAdministrator or CountryAdministrator and are subject to the existing privileged-account MFA gate. The server derives the actor from the authenticated principal. Each command requires a reason of at most 256 characters. Merge requires a different, existing, active target of the same registry type. A ministry cannot merge into an institution, or vice versa. Self-merges, inactive targets, invalid state transitions, and missing merge targets are rejected.

Each successful transition updates the entity's concurrency Version and UpdatedAt timestamp. A stale update returns HTTP 409. Merge targets are retained through a self-referencing, restrictive foreign key; merged records are not deleted or silently redirected.

## Audit

Every successful lifecycle transition writes an append-only RegistryAuditEvent in the same database transaction. The event records the entity type and identifier, action, previous and new status, actor, reason code, reason, request correlation identifier, timestamp, and (for merges) RelatedRecordId containing the target entity identifier.

## API

- POST /api/v1/registry/ministries/{organizationId}/lifecycle
- POST /api/v1/registry/institutions/{organizationId}/lifecycle

Request fields: action, reason, and optional targetId (required only for merge). Supported actions: submit, approve, activate, suspend, merge, close.

## Migration and operations

Migration 20261229070000_AddOrganizationLifecycleManagement adds merge-target references for ministries and institutions and the related-record audit field. It does not modify production infrastructure or apply a production database migration. Apply migrations through the deployment's approved release process.
