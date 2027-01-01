#!/usr/bin/env bash
set -Eeuo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck disable=SC1091
source "$ROOT/ops/backup/scripts/common.sh"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

export NEG_BACKUP_COUNTRY_CODE="YE"
export NEG_BACKUP_DEPLOYMENT_ID="production"
export NEG_BACKUP_DATABASE_NAME="neg_ye_production"
export NEG_BACKUP_DATABASE_USER="neg_ye_production_backup"
export NEG_BACKUP_DATABASE_HOST="postgres.internal"
export NEG_BACKUP_DATABASE_PORT="5432"
export NEG_BACKUP_DATABASE_PASSWORD_FILE="$work/neg_ye_production_database_password"
export RESTIC_REPOSITORY="s3:https://objects.example.test/neg-backups/neg/ye/production"
export RESTIC_PASSWORD_FILE="$work/neg_ye_production_restic_password"
export NEG_BACKUP_RPO_MINUTES="60"
export NEG_BACKUP_RTO_MINUTES="240"
export NEG_BACKUP_RETENTION_HOURLY="48"
export NEG_BACKUP_RETENTION_DAILY="35"
export NEG_BACKUP_RETENTION_WEEKLY="12"
export NEG_BACKUP_RETENTION_MONTHLY="12"
export NEG_BACKUP_RETENTION_YEARLY="5"
printf 'database-test-password\n' > "$NEG_BACKUP_DATABASE_PASSWORD_FILE"
printf 'restic-test-password\n' > "$RESTIC_PASSWORD_FILE"

neg_backup_validate_static

if NEG_BACKUP_DATABASE_NAME="neg_shared" neg_backup_validate_static 2>/dev/null; then
  echo "Expected a shared database identity to be rejected." >&2
  exit 1
fi

if RESTIC_REPOSITORY="s3:https://objects.example.test/neg-backups/neg/sa/production" neg_backup_validate_static 2>/dev/null; then
  echo "Expected a cross-country backup repository to be rejected." >&2
  exit 1
fi

if RESTIC_REPOSITORY="s3:https://objects.example.test/neg-backups/neg/ye/production-other" neg_backup_validate_static 2>/dev/null; then
  echo "Expected a repository namespace prefix collision to be rejected." >&2
  exit 1
fi

if RESTIC_PASSWORD_FILE="$work/shared-restic-password" neg_backup_validate_static 2>/dev/null; then
  echo "Expected a non-country-scoped repository key path to be rejected." >&2
  exit 1
fi

if NEG_BACKUP_RPO_MINUTES="0" neg_backup_validate_static 2>/dev/null; then
  echo "Expected a zero RPO to be rejected." >&2
  exit 1
fi

if NEG_BACKUP_DATABASE_PASSWORD_FILE="$RESTIC_PASSWORD_FILE" neg_backup_validate_static 2>/dev/null; then
  echo "Expected database and repository encryption secrets to remain separate." >&2
  exit 1
fi

export NEG_BACKUP_DATABASE_HOST="postgres.internal"
export NEG_BACKUP_DATABASE_PORT="5432"
export NEG_RESTORE_DATABASE_HOST="restore.internal"
export NEG_RESTORE_DATABASE_PORT="5432"
export NEG_RESTORE_DATABASE_NAME="neg_ye_production_restore"
export NEG_RESTORE_DATABASE_USER="neg_ye_production_restore"
export NEG_RESTORE_DATABASE_PASSWORD_FILE="$work/neg_ye_production_restore_password"
printf 'restore-test-password\n' > "$NEG_RESTORE_DATABASE_PASSWORD_FILE"
neg_backup_validate_restore_database_config

if NEG_RESTORE_DATABASE_NAME="neg_ye_staging_restore" neg_backup_validate_restore_database_config 2>/dev/null; then
  echo "Expected a cross-deployment restore target to be rejected." >&2
  exit 1
fi

if NEG_RESTORE_DATABASE_HOST="postgres.internal" NEG_RESTORE_DATABASE_PORT="5432" neg_backup_validate_restore_database_config 2>/dev/null; then
  echo "Expected a production-host restore target to be rejected." >&2
  exit 1
fi

mkdir -p "$work/bin"
cat > "$work/bin/psql" <<'STUB'
#!/usr/bin/env bash
printf '%s' "${PSQL_FAKE_RESULT:-}"
STUB
chmod +x "$work/bin/psql"
PATH="$work/bin:$PATH"
export PATH
PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|true|true|true|true|true"
export PSQL_FAKE_RESULT
neg_backup_assert_source_database
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|true|false|false|false|true|true|true|true|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected a superuser backup role to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|false|true|true|true|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected a backup role without pg_read_all_data membership to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|true|true|true|true|true|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected a replication-capable backup role to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|false|true|true|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected elevated predefined-role membership to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|false|true|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected direct table write privileges to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|true|false|true|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected sequence write privileges to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|true|true|false|true|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected schema creation privileges to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|true|true|true|false|true" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected database CREATE privileges to be rejected." >&2
  exit 1
fi
if PSQL_FAKE_RESULT="neg_ye_production|neg_ye_production_backup|true|false|false|false|false|true|true|true|true|true|true|false" neg_backup_assert_source_database 2>/dev/null; then
  echo "Expected database ownership to be rejected for the backup role." >&2
  exit 1
fi
PSQL_FAKE_RESULT="neg_ye_production_restore|neg_ye_production_restore|neg_ye_production_restore|false|false|false|true|false"
export PSQL_FAKE_RESULT
neg_backup_assert_restore_database
if PSQL_FAKE_RESULT="neg_ye_production_restore|neg_ye_production_restore|neg_ye_production_restore|false|false|false|false|false" neg_backup_assert_restore_database 2>/dev/null; then
  echo "Expected a restore role without BYPASSRLS to be rejected." >&2
  exit 1
fi

escaped="$(neg_backup_pgpass_escape 'pa:ss\word')"
[[ "$escaped" == 'pa\:ss\\word' ]]

printf 'pa:ss\word\n' > "$work/neg_ye_production_pgpass_test"
neg_backup_setup_pgpass "$work/neg_ye_production_pgpass_test" "postgres.internal" "5432" "neg_ye_production" "neg_ye_production_backup"
[[ "$(stat -c '%a' "$PGPASSFILE")" == "600" ]]
[[ "$(cat "$PGPASSFILE")" == 'postgres.internal:5432:neg_ye_production:neg_ye_production_backup:pa\:ss\\word' ]]
neg_backup_cleanup

printf 'first-line\nsecond-line\n' > "$work/neg_ye_production_multiline_password"
if neg_backup_setup_pgpass "$work/neg_ye_production_multiline_password" "postgres.internal" "5432" "neg_ye_production" "neg_ye_production_backup" 2>/dev/null; then
  echo "Expected a multiline database password to be rejected." >&2
  exit 1
fi

echo "Backup contract tests passed."
