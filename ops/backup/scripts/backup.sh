#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_static
neg_backup_require_tools restic psql pg_dump pg_restore jq
evidence_file=""
cleanup() {
  [[ -z "$evidence_file" ]] || rm -f -- "$evidence_file"
  neg_backup_cleanup
}
trap cleanup EXIT

neg_backup_configure_source_database
neg_backup_assert_source_database

# Fail closed if the remote repository has not been initialized by an operator.
restic snapshots >/dev/null

country_lower="${NEG_BACKUP_COUNTRY_CODE,,}"
deployment_db="${NEG_BACKUP_DEPLOYMENT_ID//-/_}"
host="neg-${country_lower}-${NEG_BACKUP_DEPLOYMENT_ID}"
started_epoch="$(date -u +%s)"
started_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
backup_timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
evidence_file="$(mktemp)"

# pg_dump streams directly into restic. No plaintext archive is written to a volume.
backup_result="$(
  pg_dump --format=custom --no-owner --no-acl --compress=6 \
    | restic backup --json --quiet --group-by host,tags,paths --stdin --stdin-filename "database.dump" \
        --host "$host" \
        --tag "country:$NEG_BACKUP_COUNTRY_CODE" \
        --tag "deployment:$NEG_BACKUP_DEPLOYMENT_ID" \
        --tag "kind:database" \
        --tag "database:neg_${country_lower}_${deployment_db}"
)"
snapshot_id="$(jq -er 'select(.message_type == "summary") | .snapshot_id' <<< "$backup_result" | tail -n 1)"
[[ -n "$snapshot_id" ]] || neg_backup_fail "Restic did not return a database snapshot ID." || exit 1
# Verify that the encrypted snapshot can be read back and that PostgreSQL recognizes the archive.
restic dump "$snapshot_id" database.dump | pg_restore --list >/dev/null

completed_epoch="$(date -u +%s)"
completed_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
duration_seconds="$((completed_epoch - started_epoch))"

jq -n \
  --arg status "verified" \
  --arg countryCode "$NEG_BACKUP_COUNTRY_CODE" \
  --arg deploymentId "$NEG_BACKUP_DEPLOYMENT_ID" \
  --arg databaseIdentity "neg_${country_lower}_${deployment_db}" \
  --arg snapshotId "$snapshot_id" \
  --arg backupTimestamp "$backup_timestamp" \
  --arg startedAt "$started_at" \
  --arg completedAt "$completed_at" \
  --argjson durationSeconds "$duration_seconds" \
  --argjson rpoTargetMinutes "$NEG_BACKUP_RPO_MINUTES" \
  '{status:$status,countryCode:$countryCode,deploymentId:$deploymentId,databaseIdentity:$databaseIdentity,snapshotId:$snapshotId,backupTimestamp:$backupTimestamp,startedAt:$startedAt,completedAt:$completedAt,durationSeconds:$durationSeconds,rpoTargetMinutes:$rpoTargetMinutes,archiveReadbackVerified:true}' \
  > "$evidence_file"

restic backup --group-by host,tags,paths --stdin --stdin-filename "backup-evidence.json" \
  --host "$host" \
  --tag "country:$NEG_BACKUP_COUNTRY_CODE" \
  --tag "deployment:$NEG_BACKUP_DEPLOYMENT_ID" \
  --tag "kind:backup-evidence" \
  < "$evidence_file" >/dev/null

cat "$evidence_file"
rm -f -- "$evidence_file"
