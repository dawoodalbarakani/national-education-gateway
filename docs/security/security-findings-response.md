# Security Findings: Severity and Remediation Workflow

This workflow applies to NEG code scanning, dependency alerts, secret scanning, security-focused integration tests, and externally reported vulnerabilities. It is designed for the modular monolith and preserves country deployment independence and institutional data isolation.

## Severity and target response

Severity is based on exploitability, required privileges, data sensitivity, integrity/availability impact, and the number of institutions or country deployments in the blast radius. Use the scanner severity as an initial signal, not as the only factor.

| Severity | Typical impact | Acknowledge and triage | Mitigation target | Fix target |
|---|---|---:|---:|---:|
| Critical / P0 | Active exploitation, authentication bypass, cross-country exposure, broad sensitive-data disclosure, or remote code execution | 4 hours | 24 hours | 72 hours |
| High / P1 | Tenant-boundary bypass, privilege escalation, exploitable injection, or material exposure of restricted data | 1 business day | 2 business days | 7 calendar days |
| Medium / P2 | Exploitable weakness with constrained impact or meaningful defense-in-depth gap | 3 business days | 5 business days | 30 calendar days |
| Low / P3 | Low-impact weakness with limited exploitability | 5 business days | As scheduled | 90 calendar days |

If a target cannot be met, record the reason, compensating controls, accountable owner, and an explicit review date in the linked issue. Critical and high findings require an immediate containment decision; do not wait for the next release train.

## Required triage workflow

1. Create or update a GitHub issue and link the scanner alert, affected commit, component, and environment. Do not copy secret literals or sensitive payloads into the issue.
2. Assign a severity (P0-P3), an owner, an affected-version range, and a target date. Record whether the finding is exploitable in production, test-only, or unreachable under the current deployment model.
3. Reproduce the finding or document the evidence that disproves it. For CodeQL, inspect the complete dataflow and the sensitive sink; for dependency alerts, confirm the affected package and reachable dependency path.
4. Implement a minimal fix with a regression test. Tenant and authorization fixes must include negative tests proving cross-institution access is denied at the API and PostgreSQL RLS layers where applicable.
5. Require backend/frontend CI, migration validation, CodeQL, and relevant security integration tests to pass before merge. Re-run the affected scanner after remediation.
6. Close the issue only after the fix is merged and the alert is fixed or an approved false-positive/accepted-risk rationale is recorded. Keep the evidence and remediation commit linked.

## False positives and accepted risk

Do not dismiss an alert solely because a test currently passes or because the affected code is behind an endpoint. A false-positive disposition must include the triggering dataflow, why the sensitive operation cannot be reached without the required server-side authorization, the relevant tests, reviewer, and date. Accepted risk must include compensating controls, owner, expiry/review date, and approval; it is not a permanent silent dismissal.

## Secret exposure response

Treat any potentially live credential found in source, logs, artifacts, or issue comments as compromised. Revoke or rotate it immediately, identify affected deployments and consumers, review access logs, remove the secret from active source and supported history locations, and add a regression check. Never reproduce the literal credential in a ticket, PR, terminal transcript, or report.

## Dependency and repository controls

- Dependabot alerts and automated security updates are enabled for the repository. Weekly update configuration covers GitHub Actions, NuGet API and test projects, and the npm/pnpm workspace.
- Secret scanning and push protection are enabled.
- CodeQL runs on pull requests, pushes to `main`, and the scheduled weekly scan.
- CI runs PostgreSQL-backed negative authorization, tenant-isolation, RLS, and runtime-role tests.
- Login, 2FA completion, self-registration, and federation token issuance have separate IP-partitioned fixed-window rate limits; Identity account lockout remains enabled as a second control. The in-process limiter is per API instance; deployments with multiple replicas must also enforce shared limits at the gateway or through a shared rate-limit store.
- Set `Network:TrustedProxyAddresses` to the exact reverse-proxy IPs before relying on forwarded client addresses for rate limiting. Do not trust arbitrary `X-Forwarded-For` values.
- Default limits are 300 login attempts per 5 minutes, 120 2FA completions per 5 minutes, 20 registrations per hour, and 10 federation-token issuances per minute per client IP. Override `Security:RateLimits:*` for deployment-specific traffic profiles.
- Usernames are bounded to 3–64 characters, passwords to 256 characters, authenticator codes to six ASCII digits, and recovery codes to 6–64 ASCII alphanumeric/hyphen characters. The 429 response and input bounds are represented in OpenAPI. TRACE is rejected; unhandled exception and import-persistence logs record exception types and correlation identifiers without serializing exception messages or stack traces that may contain credentials.

Repository administrators should review security-alert availability and workflow permissions whenever repository ownership, visibility, or GitHub plan settings change. An unavailable alert source must be recorded as a coverage gap, not reported as zero findings.
