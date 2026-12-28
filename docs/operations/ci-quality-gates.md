# CI and quality gates

The `CI` workflow runs for every pull request and every push to `main`.

## Required jobs

| Check | Coverage |
|---|---|
| `CI / Backend build and tests` | .NET tool restore, NuGet restore, EF migration discovery, Release build, PostgreSQL-backed integration tests |
| `CI / Frontend checks` | pnpm install, Node tests, ESLint, TypeScript validation, Next.js production build |
| `CI / Required quality gate` | Fails unless both backend and frontend jobs complete successfully |

The quality-gate job uses `if: always()` and explicit dependency-result assertions. It therefore reports failure when either required job fails or is cancelled, instead of being silently skipped.

## Test infrastructure

- Backend integration tests use an ephemeral PostgreSQL 17 service container.
- The CI-only connection string is scoped to the job and is not a production credential.
- Backend tests emit a TRX report, uploaded as the `backend-test-results` artifact for seven days.
- Jobs have bounded execution time, and superseded runs for the same pull request are cancelled.

## Protecting the main branch

Configure repository rules for `main` to require pull requests and the stable status check:

`CI / Required quality gate`

The workflow creates this check and makes it fail closed. GitHub branch-protection or ruleset settings are repository administration controls and must be enabled in repository settings by an administrator; a successful workflow run alone does not prove that the branch rule is enforced.

## Local verification

```bash
dotnet tool restore
dotnet restore tests/backend/Neg.Api.Tests/Neg.Api.Tests.csproj
dotnet build src/backend/Neg.Api/Neg.Api.csproj --configuration Release
dotnet test tests/backend/Neg.Api.Tests/Neg.Api.Tests.csproj --configuration Release
pnpm install
pnpm test:web
pnpm lint:web
pnpm typecheck:web
pnpm build:web
```
