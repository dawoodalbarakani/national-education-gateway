#!/bin/sh
set -eu

if [ -z "${ConnectionStrings__NegDatabase:-}" ]; then
  echo "ConnectionStrings__NegDatabase is required; refusing to start without a database connection."
  exit 1
fi

attempt=1
until /app/efbundle --connection "$ConnectionStrings__NegDatabase"; do
  if [ "$attempt" -ge 20 ]; then
    echo "EF Core migrations did not complete after 20 attempts."
    exit 1
  fi
  echo "Database is not ready for migrations (attempt $attempt/20); retrying in 3 seconds."
  attempt=$((attempt + 1))
  sleep 3
done

exec dotnet /app/Neg.Api.dll
