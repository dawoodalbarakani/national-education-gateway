# Country deployment profile

**API version:** v1  
**Authorization:** authenticated `PlatformAdministrator` or `CountryAdministrator`; the administrative session must satisfy the platform MFA requirement.

The national administration workspace is available at `/national-admin/country`.

## Read the profile

`GET /api/v1/registry/country`

Returns the country deployment profile, or `404` when the current deployment has not been initialized.

## Initialize the profile

`PUT /api/v1/registry/country`

Request:

```json
{
  "countryCode": "YE",
  "countryName": "Republic of Yemen",
  "timeZoneId": "Asia/Aden"
}
```

- `countryCode`: two uppercase ISO 3166-1 alpha-2 characters.
- `countryName`: required, up to 160 characters.
- `timeZoneId`: required IANA/system time-zone identifier, up to 64 characters and validated by the server.
- The deployment profile is a singleton record. Initialization is permitted only when no profile exists.
- Successful initialization creates an audit event with the authenticated actor and request correlation identifier.

## Responses

- `201`: profile initialized.
- `400`: invalid profile or unknown/invalid time zone.
- `401`: no authenticated session.
- `403`: caller lacks national administration authorization or required MFA.
- `409`: profile already initialized.

## Governance and deployment boundary

This is a one-time initialization endpoint, not a profile replacement API. The workspace intentionally presents an existing profile as read-only. A later country-profile amendment workflow must define explicit approval, audit, and deployment-impact controls before allowing changes.

The profile belongs to one national deployment. Country deployments remain operationally independent; this endpoint does not combine country registries or access institution-owned operational data. No secrets, credentials, or tenant data are stored in this profile.
