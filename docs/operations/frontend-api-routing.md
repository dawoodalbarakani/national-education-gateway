# Frontend-to-API routing

The browser uses same-origin `/api/v1/*` URLs. Next.js rewrites those requests to the API origin configured by `NEG_API_ORIGIN`.

Production default:

- Frontend: `https://neg.momken.com`
- API origin: `https://apineg.momken.com`
- Rewrite: `/api/:path*` → `https://apineg.momken.com/api/:path*`

Set `NEG_API_ORIGIN` in the frontend deployment environment to override the API origin for a country deployment or local development (for example, `http://localhost:8080`). Do not add credentials or tokens to this variable.

The same-origin browser path keeps session cookies on the frontend origin while Next.js proxies requests server-side to the API. The API must continue to validate the trusted browser Origin and enforce authentication, authorization, and institution tenant boundaries; this rewrite is transport routing, not an authorization boundary.

The frontend and API are deployed independently. Verify both the Next.js root health probe and the API `/health/ready` probe after each release.
