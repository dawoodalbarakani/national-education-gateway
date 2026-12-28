# NEG Architecture Overview

## Product direction

National Education Gateway (NEG) is a reusable, country-deployable platform for general and higher education. Each country operates an independent deployment with its own infrastructure, database, secrets, and encryption keys.

## Architectural principles

1. **National Core + Institutional Autonomy:** national capabilities are shared while institutions retain governed autonomy.
2. **Modular monolith:** deploy one cohesive application initially, with explicit module boundaries and stable contracts.
3. **Federated governance:** institutional data ownership remains with the responsible institution or authority; national services access only authorized shared data and references.
4. **On-premises first:** deployment must support country-controlled infrastructure.
5. **Arabic-first UX:** interfaces support Arabic and RTL from the foundation.

## Initial solution boundaries

- `src/backend`: ASP.NET Core application host and future domain modules.
- `src/frontend/neg-web`: Next.js App Router web application.
- `tests/backend`: backend automated tests.
- `tests/frontend`: frontend configuration and behavior tests.
- `docs/architecture`: architecture decisions and system documentation.

## Persistence foundation

The backend uses EF Core with the Npgsql PostgreSQL provider. Each country deployment supplies its own database and connection secret; credentials are never shared across country environments. Migrations are versioned with the API and applied explicitly during deployment rather than automatically at application startup. The initial migration establishes EF migration history without prematurely defining domain-owned tables.

## Frontend foundation

The web application uses Next.js App Router, React, and TypeScript. Arabic and RTL are the default document settings. Route groups organize application areas without changing public URLs; route-level loading and not-found boundaries provide consistent navigation behavior. Public configuration is validated at startup and must never contain secrets. See [the frontend guide](../../src/frontend/neg-web/README.md).

## Explicit non-goals for NEG-001

- No microservices or physical institutional nodes.
- No SIS, ERP, or LMS replacement.
- No authentication, tenant data model, or federation behavior yet.
- No production deployment configuration.

These capabilities are introduced through their dedicated delivery issues.
