# Ministry authority management API

All endpoints require an authenticated `PlatformAdministrator` or `CountryAdministrator` account. The national administration web workspace is available at `/national-admin/ministries`.

## List and inspect

- `GET /api/v1/registry/ministries`
- Optional `status` query parameter filters by `RegistryStatus`.
- `GET /api/v1/registry/ministries/{ministryId}`

Responses expose registry metadata only: identifier, code, name, status, effective dates, timestamps and concurrency version.

## Create

`POST /api/v1/registry/ministries`

Request:

```json
{
  "code": "MOE-YE",
  "name": "Ministry of Education",
  "validFrom": "2026-01-01",
  "validTo": null
}
```

The code is normalized to uppercase and must be unique. The name is required (maximum 160 characters). Effective dates must be valid. New authorities are created in `Draft`; creation is recorded in the registry audit log.

## Lifecycle

`POST /api/v1/registry/lifecycle/ministries/{ministryId}`

Body: `{ "action": "submit|approve|activate|suspend", "reason": "..." }`.

The server validates the state transition and records the actor, previous/new status, reason and correlation identifier. The UI follows the server transition matrix:

- `Draft → PendingApproval`: submit
- `PendingApproval → Approved`: approve
- `Approved → Active`: activate
- `Active → Suspended`: suspend
- `Suspended → Active`: activate

Archiving uses `POST /api/v1/registry/ministries/{ministryId}/archive` with `{ "reason": "..." }`; active and suspended authorities may be archived. Invalid transitions return conflict. Reasons are mandatory and limited to 256 characters.

## Security and data boundaries

Authorization is enforced by the API, not by navigation visibility. The workspace does not grant permissions or accept actor/status values from the browser. Ministry records are national registry metadata; the workflow does not read institutional operational records or learner/staff data. All mutations are audited server-side.
