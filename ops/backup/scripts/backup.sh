#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_static
neg_backup_require_tools restic psql pg_dump pg_restore jq sha256sum tee mkfifo awk

workdir=""
hash_pid=""
cleanup() {
  if [[ -n "$hash_pid" ]]; then
    kill "$hash_pid" >/dev/null 2>&1 || true
    wait "$hash_pid" >/dev/null 2>&1 || true
  fi
  if [[ -n "$workdir" ]]; then rm -rf -- "$workdir"; fi
  neg_backup_cleanup
}
trap cleanup EXIT

neg_backup_setup_source_database
workdir="$(mktemp -d /dev/shm/neg-backup.XXXXXX)"
source_fifo="$workdir/source-archive.fifo"
source_hash_file="$workdir/source.sha256"

mkfifo "$source_fifo"
sha256sum < "$source_fifo" > "$source_hash_file" &
hash_pid=$!

# tee sends the same in-memory stream to Restic and a FIFO-backed SHA-256 reader.
# The archive itself is never written to a regular file or persistent volume.
set +e
backup_result="$(pg_dump --format=custom --no-owner --no-acl --compress=6 \
  | tee "$source_fifo" \
  | restic backup --json --quiet --group-by host,tags,paths --stdin --stdin-filename database.dump \
      --host "neg-${NEG_BACKUP_COUNTRY_CODE,,}-${NEG_BACKUP_DEPLOYMENT_ID}" \
      --tag "country:$NEG_BACKUP_COUNTRY_CODE" \
      --tag "deployment:$NEG_BACKUP_DEPLOYMENT_ID" \
      --tag "kind:database" \
      --tag "database:${NEG_BACKUP_DATABASE_NAME}")"
backup_status=$?
set -e
if [[ "$backup_status" -ne 0 ]]; then
  wait "$hash_pid" >/dev/null 2>&1 || true
  hash_pid=""
  neg_backup_fail "PostgreSQL dump or encrypted Restic upload failed."
  exit 1
fi
wait "$hash_pid"
hash_pid=""

source_hash="$(awk '{print $1}' "$source_hash_file")"
[[ "$source_hash" =~ ^[a-f0-9]{64}$ ]] || { neg_backup_fail "Source archive SHA-256 digest is invalid."; exit 1; }

snapshot_id="$(jq -er 'select(.message_type == "summary") | .snapshot_id' <<< "$backup_result" | tail -n 1)"
[[ -n "$snapshot_id" ]] || { neg_backup_fail "Restic did not return a database snapshot identifier."; exit 1; }

# Read every encrypted chunk back and compare the complete archive digest.
readback_hash="$(restic dump "$snapshot_id" database.dump | sha256sum | awk '{print $1}')"
[[ "$readback_hash" =~ ^[a-f0-9]{64}$ && "$readback_hash" == "$source_hash" ]] \
  || { neg_backup_fail "Encrypted archive readback digest does not match the source PostgreSQL dump."; exit 1; }

# Validate the custom archive TOC as a separate structural check. pg_restore --list
# may close stdin after reading the TOC; SIGPIPE from Restic is acceptable here only
# because the complete archive was already read and digest-verified above.
set +e
restic dump "$snapshot_id" database.dump | pg_restore --list >/dev/null
readback_status=("${PIPESTATUS[@]}")
set -e
restic_status="${readback_status[0]:-1}"
pg_restore_status="${readback_status[1]:-1}"
if [[ "$pg_restore_status" != "0" || ( "$restic_status" != "0" && "$restic_status" != "141" ) ]]; then
  neg_backup_fail "PostgreSQL custom archive structural verification failed (Restic=$restic_status; pg_restore=$pg_restore_status)."
  exit 1
fi

backup_timestamp="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
evidence_file="$workdir/backup-evidence.json"
jq -n \
  --arg status "verified" \
  --arg countryCode "$NEG_BACKUP_COUNTRY_CODE" \
  --arg deploymentId "$NEG_BACKUP_DEPLOYMENT_ID" \
  --arg databaseIdentity "$NEG_BACKUP_DATABASE_NAME" \
  --arg snapshotId "$snapshot_id" \
  --arg sourceArchiveSha256 "$source_hash" \
  --arg readbackArchiveSha256 "$readback_hash" \
  --arg backupTimestamp "$backup_timestamp" \
  --argjson rpoTargetMinutes "$NEG_BACKUP_RPO_MINUTES" \
  '{status:$status,countryCode:$countryCode,deploymentId:$deploymentId,databaseIdentity:$databaseIdentity,snapshotId:$snapshotId,sourceArchiveSha256:$sourceArchiveSha256,readbackArchiveSha256:$readbackArchiveSha256,archiveReadbackVerified:true,backupTimestamp:$backupTimestamp,rpoTargetMinutes:$rpoTargetMinutes}' \
  > "$evidence_file"

restic backup --quiet --group-by host,tags,paths --stdin --stdin-filename backup-evidence.json \
  --host "neg-${NEG_BACKUP_COUNTRY_CODE,,}-${NEG_BACKUP_DEPLOYMENT_ID}" \
  --tag "country:$NEG_BACKUP_COUNTRY_CODE" \
  --tag "deployment:$NEG_BACKUP_DEPLOYMENT_ID" \
  --tag "kind:backup-evidence" \
  < "$evidence_file" >/dev/null

cat "$evidence_file"
