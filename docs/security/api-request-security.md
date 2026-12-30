# API request origin and response security

The API applies `RequestSecurityMiddleware` after authentication and before endpoint execution.

## Browser request origin validation

For unsafe HTTP methods (POST, PUT, PATCH, DELETE), the middleware validates a supplied `Origin` header, or `Referer` when Origin is absent. The origin must match an entry in `Security:AllowedOrigins`. Requests carrying `Sec-Fetch-Site: cross-site` are rejected for unsafe methods.

The production frontend origin is configured as:

- `https://neg.momken.com`

Override the list per deployment with the `Security__AllowedOrigins__0`, `Security__AllowedOrigins__1`, ... environment variables. Keep this list limited to trusted browser application origins; do not use wildcards. Local development origins should be configured only in the development environment.

Requests without Origin and Referer are permitted for non-browser clients. Browser clients must preserve the browser-generated Origin header. The middleware does not treat a caller-supplied tenant header as authority.

## Response headers

All API responses receive:

- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy: strict-origin-when-cross-origin`
- A restrictive `Permissions-Policy`
- An API-appropriate Content Security Policy with no executable or embeddable content

The API is intended to be exposed only through HTTPS at the deployment edge. Configure TLS termination and trusted proxy behavior in the hosting platform; never expose the application listener directly to the public internet.

## Verification

Automated middleware tests cover rejection of untrusted browser origins, acceptance of the configured frontend origin, safe read requests, anonymous login requests from the trusted frontend, and response security headers.
