# API foundation

The API host is an ASP.NET Core 10 application and remains part of the NEG modular monolith.

## Runtime endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/` | Basic service status and API version |
| GET | `/api/v1/system/info` | Versioned public platform metadata |
| GET | `/health` | Readiness check, including PostgreSQL connectivity |
| GET | `/health/live` | Process liveness (does not require database connectivity) |
| GET | `/health/ready` | Dependency/readiness probe, including PostgreSQL |
| GET | `/openapi/v1.json` | OpenAPI document (Development environment only) |

The OpenAPI document is intentionally not mapped in non-development environments until the deployment security policy for API documentation is defined.

## Configuration

Platform settings are bound from the `Platform` configuration section using the options pattern and validated at startup.

| Key | Default | Constraints |
|---|---|---|
| `Platform:DisplayName` | `National Education Gateway` | Required; maximum 100 characters |
| `ConnectionStrings:NegDatabase` | No default | Required; PostgreSQL connection string supplied externally |

Configure the database connection with the `ConnectionStrings__NegDatabase` environment variable or .NET User Secrets for local development. Do not put production credentials in source control, appsettings files, container images, or public frontend variables.

## Persistence and migrations

- PostgreSQL is the supported relational database for the national core.
- EF Core uses `NegDbContext` as the application persistence boundary.
- Migrations are committed under `src/backend/Neg.Api/Persistence/Migrations`.
- Application startup does not apply migrations automatically. Apply reviewed migrations as a controlled deployment step.
- The initial baseline migration intentionally contains no domain tables; domain modules own their future schema changes.
- The readiness probe checks database connectivity; liveness remains independent of external dependencies.

Install the pinned local EF tool and inspect migrations:

```bash
dotnet tool restore
dotnet ef migrations list --project src/backend/Neg.Api/Neg.Api.csproj
```

Create a migration after changing the model:

```bash
dotnet ef migrations add <MigrationName> --project src/backend/Neg.Api/Neg.Api.csproj
```

Apply migrations explicitly:

```bash
dotnet ef database update --project src/backend/Neg.Api/Neg.Api.csproj
```

The EF design-time factory reads `ConnectionStrings__NegDatabase` or `NEG_DATABASE`; it never contains a committed connection string.

## Dependency injection conventions

- Register framework and application services in `Program.cs` through `builder.Services`.
- Use the options pattern for strongly typed configuration; validate required settings at startup.
- Register cross-cutting exception handling through `IExceptionHandler`.
- Keep endpoint handlers thin and move domain behavior into application services as those modules are introduced.

## Error contract

Unhandled exceptions are logged server-side and returned as RFC 7807 Problem Details with a generic title, HTTP status, request instance, and trace identifier. Internal exception messages and stack traces are not returned to clients.

Unmatched routes and other status-code-only responses are also emitted through the Problem Details service. Clients should use the `traceId` when reporting an unexpected response.

## Country deployment profiles

See [Country deployment profiles](../operations/country-deployment-profiles.md) for the opt-in per-country configuration contract, startup validation, secret-reference rules, Data Protection key-ring isolation, public system metadata, and readiness health check.

## Versioning and boundaries

- Public application endpoints are grouped under `/api/v1`.
- Country-specific settings are deployment configuration, not hard-coded into the shared API.
- Authentication, authorization, tenant isolation, and federation are separate follow-up issues; this foundation does not imply those controls are already implemented.
