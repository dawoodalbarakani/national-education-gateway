#!/bin/sh
set -eu

if [ -z "${ConnectionStrings__NegDatabase:-}" ]; then
  echo "ConnectionStrings__NegDatabase is required for the API runtime; refusing to start without a database connection."
  exit 1
fi

# Prefer a dedicated schema-migration credential. The fallback preserves
# compatibility with existing deployments but should not be used in production.
migration_connection="${NEG_MIGRATION_DATABASE:-$ConnectionStrings__NegDatabase}"
if [ -z "$migration_connection" ]; then
  echo "NEG_MIGRATION_DATABASE (or the compatibility runtime connection) is required for schema migrations."
  exit 1
fi

attempt=1
until /app/efbundle --connection "$migration_connection"; do
  if [ "$attempt" -ge 20 ]; then
    echo "EF Core migrations did not complete after 20 attempts."
    exit 1
  fi
  echo "Database is not ready for migrations (attempt $attempt/20); retrying in 3 seconds."
  attempt=$((attempt + 1))
  sleep 3
done

unset migration_connection
exec dotnet /app/Neg.Api.dll
