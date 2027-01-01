#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_repository_identity
neg_backup_require_tools restic jq
neg_backup_latest_verified_database_snapshot >/dev/null

# Tags are part of the grouping key so database, backup evidence, and restore evidence
# retain independently within this country's deployment-specific repository.
restic forget --group-by host,tags,paths \
  --tag "country:$NEG_BACKUP_COUNTRY_CODE,deployment:$NEG_BACKUP_DEPLOYMENT_ID,kind:database" \
  --keep-hourly "$NEG_BACKUP_RETENTION_HOURLY" \
  --keep-daily "$NEG_BACKUP_RETENTION_DAILY" \
  --keep-weekly "$NEG_BACKUP_RETENTION_WEEKLY" \
  --keep-monthly "$NEG_BACKUP_RETENTION_MONTHLY" \
  --keep-yearly "$NEG_BACKUP_RETENTION_YEARLY"

restic forget --group-by host,tags,paths \
  --tag "country:$NEG_BACKUP_COUNTRY_CODE,deployment:$NEG_BACKUP_DEPLOYMENT_ID,kind:backup-evidence" \
  --keep-daily "$NEG_BACKUP_RETENTION_DAILY" \
  --keep-weekly "$NEG_BACKUP_RETENTION_WEEKLY" \
  --keep-monthly "$NEG_BACKUP_RETENTION_MONTHLY" \
  --keep-yearly "$NEG_BACKUP_RETENTION_YEARLY"

restore_evidence_snapshots="$(restic snapshots --json \
  --tag "country:$NEG_BACKUP_COUNTRY_CODE,deployment:$NEG_BACKUP_DEPLOYMENT_ID,kind:restore-evidence")"
if jq -e 'length > 0' <<< "$restore_evidence_snapshots" >/dev/null; then
  restic forget --group-by host,tags,paths \
    --tag "country:$NEG_BACKUP_COUNTRY_CODE,deployment:$NEG_BACKUP_DEPLOYMENT_ID,kind:restore-evidence" \
    --keep-daily 90 \
    --keep-weekly 52 \
    --keep-monthly 60 \
    --keep-yearly 5
fi

restic prune

printf '{"status":"retention_applied","countryCode":"%s","deploymentId":"%s"}\n' \
  "$NEG_BACKUP_COUNTRY_CODE" "$NEG_BACKUP_DEPLOYMENT_ID"
