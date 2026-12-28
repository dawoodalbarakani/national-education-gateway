# Authentication and Identity

## Credential model

NEG uses a username and password as the primary first-party sign-in credential. Email is optional profile data and is not required for account creation, password verification, or sign-in. The identity store keeps a normalized username with a unique database index so username matching is case-insensitive and duplicate-safe.

Passwords are handled by ASP.NET Core Identity's password hasher. The application stores only the resulting password hash and Identity security metadata; it never stores or logs plaintext passwords.

## Password and lockout policy

- Minimum password length: 12 characters.
- Requires uppercase, lowercase, digit, and non-alphanumeric characters.
- Requires at least four unique characters.
- Locks an account for 15 minutes after five failed password attempts.
- Username: 3-64 ASCII letters, digits, dot, underscore, or hyphen.
- Username normalization and uniqueness are enforced by ASP.NET Core Identity and PostgreSQL.

## Session security

The first-party API uses an Identity application cookie with:
- HttpOnly enabled.
- Secure-only transport.
- SameSite=Strict.
- Host-only `__Host-` cookie name and root path.
- Eight-hour absolute lifetime with sliding renewal.

Production deployments must terminate HTTPS and must not disable secure-cookie behavior. Logout requires an authenticated session. The current-user endpoint returns only the authenticated username.

## Account provisioning

Public self-registration is disabled by default using `Identity:AllowSelfRegistration=false`. It may be enabled only for controlled environments. Production account provisioning must be performed through a trusted administrative workflow; an unauthenticated public registration endpoint must not be enabled for a national deployment.

## Endpoints

| Method | Path | Behavior |
|---|---|---|
| POST | `/api/v1/auth/register` | Creates a username/password account only when self-registration is explicitly enabled. No email field is accepted or required. |
| POST | `/api/v1/auth/login` | Signs in using username and password; returns 204 or a generic 401. |
| POST | `/api/v1/auth/logout` | Clears the current authenticated session. |
| GET | `/api/v1/auth/me` | Returns the current authenticated username. |

## Database

The `AddIdentity` EF Core migration adds the standard ASP.NET Core Identity user, role, claims, login, membership, and token tables. Apply migrations through the deployment migration process; the application does not migrate the database automatically on startup.

## Boundaries

OIDC/OAuth2 federation, MFA enrollment and recovery, institutional memberships, RBAC/ABAC policy evaluation, and administrative account provisioning remain separate delivery issues. The identity user record is not itself an institutional authorization grant.
