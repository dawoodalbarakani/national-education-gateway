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

## Multi-factor authentication

Authenticator-app TOTP is supported through the standard ASP.NET Core Identity authenticator provider. The API exposes:

- `GET /api/v1/auth/2fa/status` — current enrollment and recovery-code status.
- `POST /api/v1/auth/2fa/authenticator-key` — creates or returns the enrollment secret and an `otpauth://` URI. Display the secret only to the authenticated account owner.
- `POST /api/v1/auth/2fa/enable` — verifies a current six-digit TOTP, enables MFA, and returns ten one-time recovery codes.
- `POST /api/v1/auth/2fa/disable` — disables MFA for non-privileged users after a valid TOTP. Privileged roles cannot disable MFA through this endpoint.
- `POST /api/v1/auth/2fa/recovery-codes` — rotates recovery codes after a valid TOTP; previous codes are invalidated.
- `POST /api/v1/auth/login/2fa` — completes a pending authenticator or recovery-code challenge.

Privileged roles are configured by `Identity:PrivilegedRoles` (default: `PlatformAdministrator`, `CountryAdministrator`, and `InstitutionAdministrator`). A privileged account may authenticate to establish a restricted enrollment session, but all other protected API routes are denied until MFA is enabled. The restriction is enforced in the server pipeline, not by the client.

Recovery codes are shown only once. Store them outside the application and never include them in support tickets or logs. The API does not require email for MFA enrollment or recovery.

## Administrative sessions and revocation

- Standard sessions have an eight-hour absolute cookie lifetime with sliding renewal.
- Privileged sessions have a configurable shorter lifetime through `Identity:AdministrativeSessionMinutes` (default 30 minutes; accepted range 5–120 minutes).
- Identity security stamps are validated on every authenticated request. `POST /api/v1/auth/sessions/revoke-all` rotates the user's security stamp and signs out the current session; other sessions fail validation on their next request.
- Password and MFA challenges are required again after session revocation. MFA challenge cookies are not persistent and do not remember the browser.

## Operational configuration

- `Identity:AuthenticatorIssuer` controls the issuer label in authenticator applications.
- `Identity:PrivilegedRoles` defines the role names subject to mandatory MFA.
- `Identity:AdministrativeSessionMinutes` controls privileged session lifetime.
- The standard Identity schema already stores the authenticator key, enabled flag, and hashed recovery codes; this feature does not add plaintext secret or recovery-code columns.

## Boundaries

Privileged account provisioning and provider-initiated single logout remain separate delivery issues. Institutional membership administration is described in [the membership lifecycle guide](institutional-memberships.md). The identity user record is not itself an institutional authorization grant.
