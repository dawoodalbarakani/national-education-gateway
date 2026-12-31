#!/usr/bin/env bash
set -Eeuo pipefail

# shellcheck disable=SC1091
source /usr/local/bin/neg-backup/common.sh

neg_backup_setup_pgpass \
  "$NEG_BACKUP_DATABASE_PASSWORD_FILE" \
  "$PGHOST" "$PGPORT" "$PGDATABASE" "$PGUSER"
trap neg_backup_cleanup EXIT

neg_backup_assert_source_database
visible_rows="$(psql -XAt -v ON_ERROR_STOP=1 -c 'SELECT count(*) FROM public.backup_rls_probe;')"
[[ "$visible_rows" == "2" ]] || neg_backup_fail "BYPASSRLS backup role did not read all forced-RLS test rows." || exit 1
if psql -XAt -v ON_ERROR_STOP=1 -c "BEGIN; SET LOCAL neg.tenant_id = '11111111-1111-4111-8111-111111111111'; INSERT INTO public.backup_rls_probe VALUES ('11111111-1111-4111-8111-111111111111', 'must-not-write'); COMMIT;" >/dev/null 2>&1; then
  neg_backup_fail "Read-only backup role unexpectedly modified tenant data."
  exit 1
fi

pg_dump --format=custom --no-owner --no-acl --compress=6 \
  | pg_restore --list >/dev/null

printf 'PostgreSQL 17 backup-role least-privilege and forced-RLS dump smoke test passed.\n'
