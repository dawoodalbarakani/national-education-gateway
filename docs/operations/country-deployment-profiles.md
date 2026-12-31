# NEG country deployment profiles

## Purpose and isolation model

NEG remains a modular monolith. Each country operates an independent deployment of the same application image; countries do not share an application database, runtime secrets, authentication clients, data-protection key rings, or storage namespace. Institutional autonomy remains logical within its country deployment. This phase does not introduce cross-country federation or a shared multi-country database.

`CountryDeployment` is deployment configuration, not an editable database record. The existing `CountryDeploymentProfile` table remains the governed country identity record. When deployment-profile enforcement is enabled, the readiness check requires that database record to be active and match the country code, name, and time zone from the deployment configuration.

The configuration is opt-in for backward compatibility. With `CountryDeployment:Enabled=false` (the default), existing single-country installations continue to run in legacy mode. A country deployment must set the section to `true` only after its separate database, secrets, key material, and persistent volumes have been provisioned.

## Required per-country configuration

| Setting | Requirement | Isolation rule |
|---|---|---|
| `DeploymentId` | Lowercase deployment slug | Unique per country/environment |
| `CountryCode` / `CountryName` | ISO alpha-2 code and display name | Must match the database country profile |
| `PublicOrigin` / `ApiOrigin` | HTTPS origins | Country-specific domains |
| `AllowedOrigins` | Explicit trusted browser origins | Must include `PublicOrigin`; merged with the security middleware allowlist |
| `DefaultCulture` / `SupportedCultures` / `TimeZoneId` | Supported cultures and time zone | Request localization is applied per country deployment, not a global shared default |
| `DatabaseIdentity` | `neg_{country}_{deployment}` and exact PostgreSQL database name | Separate database per country deployment |
| `DatabaseUserIdentity` | `neg_{country}_{deployment}_app` and exact PostgreSQL role | Separate least-privilege database credential per country deployment |
| `DatabaseSecretReference` | `env://NEG_{COUNTRY}_{DEPLOYMENT}_...` | Must resolve to the exact runtime `ConnectionStrings:NegDatabase` value |
| `SecretNamespace` | `neg/{country}/{deploymentId}` | Separate namespace in the secret manager |
| `EncryptionKeyReference` | `vault://{SecretNamespace}/keys/...` | Reference to a country-scoped KMS key; never key material |
| `DataProtectionKeyRingPath` | Persistent absolute volume path | Path must include country code and deployment ID |
| Data-protection certificate refs | Country-scoped environment references | PFX and password are injected as secrets and protect the persistent key ring |
| OIDC provider `ClientSecretReference` | Country-and-deployment-scoped `env://` reference | Inline `ClientSecret` values are rejected when enforcement is enabled |
| Integration `CredentialSecretReference` | Country-and-deployment-scoped `env://` reference | Integration credentials are injected by the deployment secret manager |
| `InfrastructureRegion` / `StorageNamespace` | Explicit deployment metadata | Storage namespace must be country/deployment-specific |

`EnvironmentSecretReferenceResolver` resolves `env://VARIABLE_NAME` references from process environment variables only; it deliberately ignores appsettings and other configuration providers so a committed configuration file cannot satisfy a secret reference. The `vault://` encryption-key value is an external key-management reference recorded for deployment governance; it is not interpreted as key material by the application. Data Protection uses the separately mounted PFX certificate to encrypt its persistent key ring.

## Example configuration (illustrative only)

The following values are placeholders, not production credentials. Replace the country code, origins, database name, region, and deployment ID for each country. Inject the referenced environment variables from that country's secret manager; never commit their values.

```json
{
  "CountryDeployment": {
    "Enabled": true,
    "DeploymentId": "production",
    "CountryCode": "YE",
    "CountryName": "Example Country",
    "PublicOrigin": "https://portal.example.test",
    "ApiOrigin": "https://api.example.test",
    "AllowedOrigins": ["https://portal.example.test"],
    "DefaultCulture": "ar-YE",
    "SupportedCultures": ["ar-YE", "en"],
    "TimeZoneId": "Asia/Aden",
    "DatabaseIdentity": "neg_ye_production",
    "DatabaseUserIdentity": "neg_ye_production_app",
    "DatabaseSecretReference": "env://NEG_YE_PRODUCTION_DATABASE_URL",
    "SecretNamespace": "neg/ye/production",
    "EncryptionKeyReference": "vault://neg/ye/production/keys/data-protection",
    "DataProtectionKeyRingPath": "/var/lib/neg/ye/production/keys",
    "DataProtectionCertificatePathReference": "env://NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PATH",
    "DataProtectionCertificatePasswordReference": "env://NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PASSWORD",
    "InfrastructureRegion": "country-region-1",
    "StorageNamespace": "neg-ye-production-storage",
    "DeploymentEnvironment": "Production",
    "Integrations": {
      "sis": {
        "Enabled": true,
        "Endpoint": "https://sis.example.test/api",
        "CredentialSecretReference": "env://NEG_YE_PRODUCTION_SIS_CLIENT_SECRET"
      }
    }
  },
  "Authentication": {
    "OidcProviders": {
      "entra": {
        "Enabled": true,
        "Authority": "https://identity.example.test",
        "ClientId": "neg-country-client",
        "ClientSecretReference": "env://NEG_YE_PRODUCTION_OIDC_ENTRA_CLIENT_SECRET"
      }
    }
  }
}
```

The database connection must be injected twice by reference to the same secret value:

- `ConnectionStrings__NegDatabase` — consumed by EF Core at runtime.
- `NEG_YE_PRODUCTION_DATABASE_URL` — referenced by `DatabaseSecretReference` and validated against the runtime connection string.
- `NEXT_PUBLIC_API_BASE_URL` — set on the frontend build to the exact same `ApiOrigin` for this country deployment.

The database name in both values must exactly match `DatabaseIdentity` (`neg_{country}_{deployment}`), and the PostgreSQL username must match `DatabaseUserIdentity` (`neg_{country}_{deployment}_app`). The deployment ID is part of the database, key-ring, storage, and secret namespaces so staging and production for the same country cannot reuse those resources. Use a country-specific database name and credentials. A shared PostgreSQL server may host isolated databases if operational policy permits, but no two country deployments may point to the same database.

## Startup and runtime enforcement

1. `CountryDeploymentOptionsValidator` validates HTTPS origins, culture/time zone identifiers, country-specific request localization, country-specific database naming, matching database secret references, secret namespaces, key-ring paths, OIDC references, integration endpoints, and storage metadata at startup.
2. OIDC client secrets are resolved only from the configured country-scoped reference in enforced mode. Inline `ClientSecret` values are rejected.
3. Data Protection uses `SetApplicationName("neg:{CountryCode}:{DeploymentId}")`, a deployment-specific persistent key-ring volume, and the mounted PFX certificate. The authentication cookie name is also scoped by country and deployment ID. This prevents cookie/key-ring compatibility across countries and environments.
4. The request-origin security middleware trusts the country deployment's configured origins in addition to any legacy global allowlist.
5. `/api/v1/system/info` exposes only safe public country metadata (country code/name, public/API origins, culture, and time zone). It never returns secret references, secret values, database identities, key references, or infrastructure details.
6. `/health/ready` includes `country-deployment-profile`; it is unhealthy if the active database country profile is missing or does not match the deployment configuration. `/health/live` remains independent so the service can be repaired.

## Coolify deployment checklist

For every country, provision a separate Coolify application/service configuration with:

- A unique public domain and API domain.
- A separate PostgreSQL database and database credential.
- A separate secret-manager namespace and OIDC/integration client credentials.
- A separate PFX certificate/private key for Data Protection and a persistent key-ring volume.
- A country-specific storage namespace and infrastructure region.
- `CountryDeployment:Enabled=true` only after the corresponding country registry profile has been initialized with matching code, name, and time zone.

Do not copy a production `.env`, database URL, OIDC client secret, PFX, or data-protection key ring between countries. The application does not provide an API to export these secrets. Cross-country federation, if later enabled, must use explicit federation contracts and scoped credentials rather than shared infrastructure credentials.

## Operational checks

- Verify `/api/v1/system/info` contains the expected public country metadata and no sensitive configuration.
- Verify `/health/ready` reports `country-deployment-profile=healthy` and the database check is healthy.
- Verify an OIDC challenge uses only the configured provider for this deployment and that its client secret is resolved from the country namespace.
- Verify the data-protection volume is persistent across container replacement and the PFX is readable only by the API service identity.
- Verify the database name, secret namespace, storage namespace, and key reference are unique in the country deployment inventory.
- Perform a restore drill using only that country's database backup and key material.
