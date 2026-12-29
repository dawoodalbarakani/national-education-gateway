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

## Authorization boundary

Institution authorization is evaluated within the country deployment and is always scoped to an institution. Memberships are required to be active and unexpired; roles and permission grants are institution-bound. The authorization evaluator combines explicit RBAC permission grants with ABAC checks for resource ownership, department scope, and classification clearance. Missing identity, membership, trusted resource context, or permission is denied. Every evaluated decision is persisted with a reason code and correlation identifier.

Each country deployment has one immutable country identity profile (ISO alpha-2 code, official name, and IANA time-zone identifier) stored locally in that deployment's database. Ministry authorities are separately identified by stable UUIDs and unique normalized codes, with effective dates and explicit active, suspended, and archived lifecycle states. Registry writes are restricted to country/platform administrators and produce append-only audit events with actor, reason, correlation identifier, and timestamp. No cross-country registry database or shared country tenant is introduced. Regional administrative structures are configured per country deployment rather than hardcoded: each deployment defines its own ordered unit types and parent-type relationships, then records regions, governorates, districts, or other subordinate units under those rules. Hierarchy mutations are role/MFA gated and audited with old/new parent references. See [administrative hierarchy governance](administrative-hierarchy.md). Educational institutions are registered independently from their ministry authorities and administrative locations. Each institution has a stable national registry code, configurable type, ownership classification, supervising ministry, optional administrative-unit location, and a governed active/suspended/retired lifecycle. Changes are audited and institution codes remain immutable. See [institution registry governance](../security/institution-registry.md).

## Explicit non-goals for NEG-001

- No microservices or physical institutional nodes.
- No SIS, ERP, or LMS replacement.
- No authentication, tenant data model, or federation behavior yet.
- No production deployment configuration.

These capabilities are introduced through their dedicated delivery issues.


## Educational institution registry

The country deployment also owns its educational institution registry: institutions have deployment-unique codes, configurable types, authority and optional administrative-area references, controlled lifecycle transitions, and append-only audit history. This is a national reference registry, not a replacement for institutional SIS/ERP/LMS systems. See [institution registry governance](educational-institution-registry.md).


## Organization lifecycle

Ministry authorities and educational institutions follow a governed lifecycle (draft, approval, activation, suspension, merge, and closure). Lifecycle transitions are role/MFA protected, concurrency-versioned, and audited; merge targets remain explicitly linked rather than deleted. See [organization lifecycle governance](../security/organization-lifecycle.md).


## Federation boundary

The country deployment exposes a versioned Federation Hub boundary for explicitly authorized institution-to-institution exchanges. Each federation partner is a machine identity bound to its destination institution; every payload must pass a current owner-approved data-sharing policy and a strict versioned payload contract. Federation exchange records and audit events are protected by source/destination RLS. The hub does not introduce a shared cross-country database or global institution directory. See [Federation Hub security and API contracts](../security/federation-hub.md) and [OpenAPI contract v1](../openapi/federation-v1.yaml).


## Institution integration connectors

Institution integrations are registered as institution-owned connectors with a governed lifecycle (Draft, Configured, Enabled, Disabled, Retired). Connector configuration contains no secret values; credentials are represented only by external secret-manager references. Health reports gate activation and unhealthy reports automatically disable enabled connectors. Connector state, health, and audit data are tenant-isolated by PostgreSQL RLS. See [connector lifecycle security](../security/integration-connectors.md) and [connector API contract v1](../openapi/connectors-v1.yaml).


## Institution data import pipeline

Institution data imports use a versioned JSON pipeline with per-domain schemas, batch and row idempotency, record-key deduplication, CreateOnly/Upsert modes, append-only attempt history, and bounded retries. Validated records enter an institution-owned staging sink for later domain adapters; the import core does not replace SIS/LMS/ERP systems. See [import pipeline security and operations](../security/import-pipelines.md) and [import API contract v1](../openapi/imports-v1.yaml).
