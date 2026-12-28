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
- `src/frontend`: Next.js web applications and shared frontend packages as they emerge.
- `tests/backend`: backend automated tests.
- `docs/architecture`: architecture decisions and system documentation.

## Explicit non-goals for NEG-001

- No microservices or physical institutional nodes.
- No SIS, ERP, or LMS replacement.
- No authentication, tenant data model, database schema, or federation behavior yet.
- No production deployment configuration.

These capabilities are introduced through their dedicated delivery issues.
