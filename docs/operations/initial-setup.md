# Initial platform setup

The Next.js proxy checks `GET /api/v1/system/setup/status` for frontend page requests. If no user is assigned one of the platform, country, or institution administrator roles, visitors are redirected to `/setup`; once an administrator exists, direct visits to `/setup` are redirected to `/`.

The setup page does not use an expiring setup token or a time-based window. It remains available until the first administrator is successfully created. `POST /api/v1/system/setup` creates the first `PlatformAdministrator` using the username/password identity model.

The API serializes concurrent bootstrap attempts with a PostgreSQL transaction-scoped advisory lock and rechecks for an administrator inside the transaction. Once an administrator exists, setup returns HTTP 409 and cannot create another bootstrap administrator. The initial administrator must enroll multi-factor authentication before using privileged endpoints.

The status endpoint is public and returns only the boolean `setupRequired`; it does not disclose account names or other identity data.
