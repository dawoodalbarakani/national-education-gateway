# Contributing

## Working agreements

- Keep the national core as a modular monolith; do not introduce microservices in the initial release.
- Preserve independent country deployments and logical institutional autonomy.
- Keep institutional data access enforced on the server side.
- Do not commit credentials, private keys, connection strings, or production data.
- Add or update automated tests for behavior changes.
- Document architecture decisions that affect module boundaries or public contracts.

## Pull requests

- Every pull request must pass `CI / Required quality gate`, which aggregates backend and frontend results.
- The CI workflow runs PostgreSQL-backed integration tests and uploads backend TRX results for inspection.
- Repository administrators should require `CI / Required quality gate` in the `main` branch rules.


1. Link the relevant GitHub Issue.
2. Explain the change and its architectural impact.
3. Include test evidence and any migration or configuration notes.
4. Keep pull requests focused and avoid unrelated formatting changes.

## Local prerequisites

- .NET SDK 10.0.100 or a compatible later feature band.
- Node.js 22.
- pnpm 10.
- PostgreSQL will be introduced with the persistence foundation; no database is required for the initial health endpoint.

## CI and quality gates

See [CI quality gates](docs/operations/ci-quality-gates.md) for the workflow contract, test infrastructure, and main-branch protection requirements.

## Initial checks

```bash
dotnet test tests/backend/Neg.Api.Tests/Neg.Api.Tests.csproj
dotnet build src/backend/Neg.Api/Neg.Api.csproj --no-restore
pnpm install
pnpm lint:web
pnpm typecheck:web
pnpm build:web
```

Run `dotnet restore` before the backend build when dependencies have not yet been restored.
