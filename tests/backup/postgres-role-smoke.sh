#!/usr/bin/env bash
set -Eeuo pipefail

# shellcheck disable=SC1091
source /usr/local/bin/neg-backup/common.sh

work="$(mktemp -d /dev/shm/neg-backup-postgres-smoke.XXXXXX)"
source_fifo="$work/source-archive.fifo"
source_hash_file="$work/source.sha256"
hash_pid=""
cleanup() {
  if [[ -n "$hash_pid" ]]; then kill "$hash_pid" >/dev/null 2>&1 || true; wait "$hash_pid" >/dev/null 2>&1 || true; fi
  rm -rf -- "$work"
  neg_backup_cleanup
}
trap cleanup EXIT

neg_backup_setup_pgpass \
  "$NEG_BACKUP_DATABASE_PASSWORD_FILE" \
  "$PGHOST" "$PGPORT" "$PGDATABASE" "$PGUSER"

export NEG_BACKUP_COUNTRY_CODE=YE
export NEG_BACKUP_DEPLOYMENT_ID=production
export RESTIC_REPOSITORY="$work/restic-repository"
export RESTIC_PASSWORD_FILE="$work/restic-password"
printf 'ci-only-restic-smoke-key\n' > "$RESTIC_PASSWORD_FILE"
restic init >/dev/null

neg_backup_assert_source_database
visible_rows="$(psql -XAt -v ON_ERROR_STOP=1 -c 'SELECT count(*) FROM public.backup_rls_probe;')"
[[ "$visible_rows" == "2" ]] || neg_backup_fail "BYPASSRLS backup role did not read all forced-RLS test rows." || exit 1
if psql -XAt -v ON_ERROR_STOP=1 -c "BEGIN; SET LOCAL neg.tenant_id = '11111111-1111-4111-8111-111111111111'; INSERT INTO public.backup_rls_probe VALUES ('11111111-1111-4111-8111-111111111111', 'must-not-write'); COMMIT;" >/dev/null 2>&1; then
  neg_backup_fail "Read-only backup role unexpectedly modified tenant data."
  exit 1
fi

mkfifo "$source_fifo"
sha256sum < "$source_fifo" > "$source_hash_file" &
hash_pid=$!
backup_result="$(pg_dump --format=custom --no-owner --no-acl --compress=6 \
  | tee "$source_fifo" \
  | restic backup --json --quiet --group-by host,tags,paths --stdin --stdin-filename database.dump \
      --host neg-ye-production --tag country:YE --tag deployment:production \
      --tag kind:database --tag database:neg_ye_production)"
wait "$hash_pid"
hash_pid=""
snapshot_id="$(jq -er 'select(.message_type == "summary") | .snapshot_id' <<< "$backup_result" | tail -n 1)"
source_hash="$(awk '{print $1}' "$source_hash_file")"
readback_hash="$(restic dump "$snapshot_id" database.dump | sha256sum | awk '{print $1}')"
[[ "$source_hash" =~ ^[a-f0-9]{64}$ && "$source_hash" == "$readback_hash" ]]

set +e
restic dump "$snapshot_id" database.dump | pg_restore --list >/dev/null
readback_status=("${PIPESTATUS[@]}")
set -e
restic_status="${readback_status[0]:-1}"
pg_restore_status="${readback_status[1]:-1}"
[[ "$pg_restore_status" == "0" && ( "$restic_status" == "0" || "$restic_status" == "141" ) ]]

evidence_file="$work/backup-evidence.json"
jq -n --arg snapshotId "$snapshot_id" --arg sourceArchiveSha256 "$source_hash" \
  --arg readbackArchiveSha256 "$readback_hash" \
  '{status:"verified",countryCode:"YE",deploymentId:"production",databaseIdentity:"neg_ye_production",snapshotId:$snapshotId,sourceArchiveSha256:$sourceArchiveSha256,readbackArchiveSha256:$readbackArchiveSha256,archiveReadbackVerified:true}' \
  > "$evidence_file"
restic backup --quiet --group-by host,tags,paths --stdin --stdin-filename backup-evidence.json \
  --host neg-ye-production --tag country:YE --tag deployment:production --tag kind:backup-evidence \
  < "$evidence_file" >/dev/null
verified_backup="$(neg_backup_latest_verified_database_snapshot)"
IFS='|' read -r verified_id _ verified_status <<< "$verified_backup"
[[ "$verified_id" == "$snapshot_id" && "$verified_status" == "verified" ]]

printf 'PostgreSQL 17 backup-role least-privilege, forced-RLS, streamed Restic, full-digest readback, and archive-structure smoke test passed.\n'
