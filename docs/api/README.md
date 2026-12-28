# API foundation

The API host is an ASP.NET Core 10 application and remains part of the NEG modular monolith.

## Runtime endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/` | Basic service status and API version |
| GET | `/api/v1/system/info` | Versioned public platform metadata |
| GET | `/health` | Readiness-compatible health check |
| GET | `/health/live` | Process liveness |
| GET | `/health/ready` | Dependency/readiness probe |
| GET | `/openapi/v1.json` | OpenAPI document (Development environment only) |

The OpenAPI document is intentionally not mapped in non-development environments until the deployment security policy for API documentation is defined.

## Configuration

Platform settings are bound from the `Platform` configuration section using the options pattern and validated at startup.

| Key | Default | Constraints |
|---|---|---|
| `Platform:DisplayName` | `National Education Gateway` | Required; maximum 100 characters |

Environment-specific values must be supplied through deployment configuration or environment variables. Do not commit credentials or deployment secrets.

## Dependency injection conventions

- Register framework and application services in `Program.cs` through `builder.Services`.
- Use the options pattern for strongly typed configuration; validate required settings at startup.
- Register cross-cutting exception handling through `IExceptionHandler`.
- Keep endpoint handlers thin and move domain behavior into application services as those modules are introduced.

## Error contract

Unhandled exceptions are logged server-side and returned as RFC 7807 Problem Details with a generic title, HTTP status, request instance, and trace identifier. Internal exception messages and stack traces are not returned to clients.

Unmatched routes and other status-code-only responses are also emitted through the Problem Details service. Clients should use the `traceId` when reporting an unexpected response.

## Versioning and boundaries

- Public application endpoints are grouped under `/api/v1`.
- Country-specific settings are deployment configuration, not hard-coded into the shared API.
- Authentication, authorization, tenant isolation, persistence, and federation are separate follow-up issues; this foundation does not imply those controls are already implemented.
