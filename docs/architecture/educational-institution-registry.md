# Educational Institution Registry

## Purpose and deployment boundary

The registry assigns a stable national identifier to each educational institution within one country deployment. Records remain in that deployment's PostgreSQL database; there is no cross-country shared registry. Institutional autonomy remains logical and is not replaced by a central SIS, ERP, or LMS.

## Registry model

Each institution has:
- A stable UUID and a unique, normalized registry code within the country deployment.
- An official legal name and a display name.
- A configurable institution type (for example, school, technical institute, university, or training centre).
- A responsible ministry authority and an optional administrative unit.
- An ownership classification and owner name.
- A lifecycle status, effective dates, creation/update timestamps, and an optimistic concurrency version.

Institution type keys are unique within the country deployment. Institution codes are globally unique within that deployment and are not reused when a record is retired. The type and ministry authority references are protected from deletion. Administrative-unit and authority references must exist and be active when an institution is created or updated.

## Lifecycle

- New records are created active.
- Active records may be suspended or retired.
- Suspended records may be reactivated or retired.
- Retired records are archived and cannot be reactivated or edited.
- Every create, update, suspension, activation, and retirement is written to the append-only registry audit log in the same database transaction as the record change.
- Updates and lifecycle transitions use optimistic concurrency to prevent silent overwrites.

All write requests derive the actor from the authenticated identity. Callers cannot supply an actor ID or initial lifecycle state. Update and lifecycle requests require a reason, which is recorded with the action, actor, timestamp, and request correlation ID.

## Authorization

All institution registry routes require PlatformAdministrator or CountryAdministrator. The platform's privileged-account MFA enforcement applies before the routes execute. Institution membership roles do not grant national registry administration authority.

## API

- GET /api/v1/registry/institutions/types
- POST /api/v1/registry/institutions/types
- GET /api/v1/registry/institutions — filters: institutionTypeId, ministryAuthorityId, administrativeUnitId, status.
- POST /api/v1/registry/institutions
- GET /api/v1/registry/institutions/{institutionId}
- PUT /api/v1/registry/institutions/{institutionId}
- POST /api/v1/registry/institutions/{institutionId}/suspend
- POST /api/v1/registry/institutions/{institutionId}/activate
- POST /api/v1/registry/institutions/{institutionId}/retire

Registry audit history is read through GET /api/v1/registry/audit?recordType=EducationalInstitution&recordId={id} and is restricted to country/platform administrators.

## Migration and operations

Migration 20261229060000_AddEducationalInstitutionRegistry creates the institution type and institution tables, their foreign keys, validity constraint, and uniqueness/lookup indexes. Apply the standard EF Core migration workflow for the target country deployment. No production database or deployment was modified as part of this change.
