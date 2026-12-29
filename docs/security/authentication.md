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
- SameSite=Lax.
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

## OIDC / OAuth 2.0 federation

OIDC providers are disabled unless explicitly configured. Configure each trusted provider through the deployment secret/configuration store; do not commit client secrets.

Example environment configuration:

- `Authentication__OidcProviders__national__Enabled=true`
- `Authentication__OidcProviders__national__Authority=https://identity.example.gov`
- `Authentication__OidcProviders__national__ClientId=<client-id>`
- `Authentication__OidcProviders__national__ClientSecret=<secret>`

Provider names must be lowercase URL-safe identifiers. The callback URI to register at the identity provider is `https://<neg-host>/signin-oidc/<provider-name>`. The API exposes:

- `GET /api/v1/auth/external/{provider}/challenge` — starts external sign-in.
- `GET /api/v1/auth/external/{provider}/link` — starts linking for the currently authenticated local user.
- `GET /api/v1/auth/external/callback` — fixed application callback used after OIDC middleware validates the provider response.

The middleware uses Authorization Code flow with PKCE, HTTPS metadata, signed-token validation, issuer/audience/lifetime validation, nonce validation, and its built-in state/correlation protection. Correlation and nonce cookies are Secure, HttpOnly, and SameSite=None. The first-party application cookie uses SameSite=Lax so the authenticated local session is available on the provider's top-level GET callback during account linking.

The configured scopes are limited to `openid` and `profile`; email is neither required nor used as an account key. External identities are keyed by the provider scheme and the stable OIDC subject. A successful external login requires an existing linked external login. New users are never provisioned automatically and accounts are never linked by matching email. A user must first authenticate locally and explicitly start the link flow.

The login callback returns 204 when the external identity is linked, 409 when it is not linked, and 423 when the local account is locked. The link callback returns 204 on success or 409 when the external identity is already linked. Provider errors return a generic 401 response; implementation details are not exposed.

## Boundaries

MFA enrollment and recovery, privileged account provisioning, and provider-initiated single logout remain separate delivery issues. Institutional membership administration is described in [the membership lifecycle guide](institutional-memberships.md). The identity user record is not itself an institutional authorization grant.
