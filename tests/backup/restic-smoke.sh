#!/usr/bin/env bash
set -Eeuo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck disable=SC1091
source "$ROOT/ops/backup/scripts/common.sh"

work="$(mktemp -d)"
source_fifo="$work/source-archive.fifo"
source_hash_file="$work/source.sha256"
hash_pid=""
cleanup() {
  if [[ -n "$hash_pid" ]]; then kill "$hash_pid" >/dev/null 2>&1 || true; wait "$hash_pid" >/dev/null 2>&1 || true; fi
  rm -rf -- "$work"
}
trap cleanup EXIT
export RESTIC_REPOSITORY="$work/repository"
export RESTIC_PASSWORD_FILE="$work/neg_ye_production_restic_password"
export NEG_BACKUP_COUNTRY_CODE="YE"
export NEG_BACKUP_DEPLOYMENT_ID="production"
printf 'restic-smoke-key\n' > "$RESTIC_PASSWORD_FILE"

restic init >/dev/null

mkfifo "$source_fifo"
sha256sum < "$source_fifo" > "$source_hash_file" &
hash_pid=$!
backup_json="$(printf 'neg-backup-stream-smoke\n' | tee "$source_fifo" | restic backup --json --quiet \
  --group-by host,tags,paths --stdin --stdin-filename database.dump \
  --host neg-ye-production \
  --tag country:YE --tag deployment:production --tag kind:database --tag database:neg_ye_production)"
wait "$hash_pid"
hash_pid=""
snapshot_id="$(jq -er 'select(.message_type == "summary") | .snapshot_id' <<< "$backup_json" | tail -n 1)"
[[ -n "$snapshot_id" ]]
source_hash="$(awk '{print $1}' "$source_hash_file")"
readback_hash="$(restic dump "$snapshot_id" database.dump | sha256sum | awk '{print $1}')"
[[ "$source_hash" == "$readback_hash" ]]
[[ "$(restic dump "$snapshot_id" database.dump)" == "neg-backup-stream-smoke" ]]

printf '{"status":"verified","countryCode":"YE","deploymentId":"production","databaseIdentity":"neg_ye_production","snapshotId":"%s","sourceArchiveSha256":"%s","readbackArchiveSha256":"%s","archiveReadbackVerified":true}\n' "$snapshot_id" "$source_hash" "$readback_hash" \
  | restic backup --quiet --group-by host,tags,paths --stdin --stdin-filename backup-evidence.json \
      --host neg-ye-production --tag country:YE --tag deployment:production --tag kind:backup-evidence >/dev/null

verified_backup="$(neg_backup_latest_verified_database_snapshot)"
IFS='|' read -r verified_id verified_epoch verified_status <<< "$verified_backup"
[[ "$verified_id" == "$snapshot_id" && "$verified_status" == "verified" ]]
[[ "$verified_epoch" =~ ^[0-9]+$ ]]

# A different deployment in the same test repository must not enter the production filter.
printf 'staging-backup\n' | restic backup --quiet --group-by host,tags,paths --stdin --stdin-filename database.dump \
  --host neg-ye-staging --tag country:YE --tag deployment:staging --tag kind:database --tag database:neg_ye_staging >/dev/null
production_snapshots="$(restic snapshots --json --tag country:YE,deployment:production,kind:database)"
staging_snapshots="$(restic snapshots --json --tag country:YE,deployment:staging,kind:database)"
[[ "$(jq 'length' <<< "$production_snapshots")" -eq 1 ]]
[[ "$(jq 'length' <<< "$staging_snapshots")" -eq 1 ]]

printf '{"status":"passed","countryCode":"YE","deploymentId":"production","restoreDatabaseIdentity":"neg_ye_production_restore","snapshotId":"%s","rpoMet":true,"rtoMet":true}\n' "$snapshot_id" \
  | restic backup --quiet --group-by host,tags,paths --stdin --stdin-filename restore-evidence.json \
      --host neg-ye-production --tag country:YE --tag deployment:production --tag kind:restore-evidence >/dev/null
restore_evidence_snapshots="$(restic snapshots --json --tag country:YE,deployment:production,kind:restore-evidence)"
restore_evidence_id="$(jq -er 'sort_by(.time) | last | .short_id' <<< "$restore_evidence_snapshots")"
restore_evidence_epoch="$(jq -er 'sort_by(.time) | last | .time | sub("\\.[0-9]+Z$"; "Z") | fromdateiso8601' <<< "$restore_evidence_snapshots")"
[[ "$restore_evidence_epoch" =~ ^[0-9]+$ ]]
restore_evidence="$(restic dump "$restore_evidence_id" restore-evidence.json)"
[[ "$(jq -er '.status' <<< "$restore_evidence")" == "passed" ]]
restore_evidence_valid="$(jq -r --arg country "YE" --arg deployment "production" \
  --arg restore_database "neg_ye_production_restore" \
  '.status == "passed" and .countryCode == $country and .deploymentId == $deployment and .restoreDatabaseIdentity == $restore_database and .rpoMet == true and .rtoMet == true' \
  <<< "$restore_evidence")"
[[ "$restore_evidence_valid" == "true" ]]

restic forget --group-by host,tags,paths --tag country:YE,deployment:production,kind:database \
  --keep-hourly 48 --keep-daily 35 --keep-weekly 12 --keep-monthly 12 --keep-yearly 5 >/dev/null
restic forget --group-by host,tags,paths --tag country:YE,deployment:production,kind:backup-evidence \
  --keep-daily 35 --keep-weekly 12 --keep-monthly 12 --keep-yearly 5 >/dev/null
restic forget --group-by host,tags,paths --tag country:YE,deployment:production,kind:restore-evidence \
  --keep-daily 90 --keep-weekly 52 --keep-monthly 60 --keep-yearly 5 >/dev/null
restic prune >/dev/null
restic check --read-data-subset=5% >/dev/null

printf 'Restic streaming, verified-snapshot resolution, tag isolation, evidence readback, retention, and integrity checks passed.\n'
