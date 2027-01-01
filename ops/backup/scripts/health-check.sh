#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_repository_identity
neg_backup_require_tools restic jq

now_epoch="$(date -u +%s)"
country_tag="country:$NEG_BACKUP_COUNTRY_CODE"
deployment_tag="deployment:$NEG_BACKUP_DEPLOYMENT_ID"
backup_evidence_status="missing_or_invalid"
backup_verified="false"
backup_age_minutes="999999"
if verified_backup="$(neg_backup_latest_verified_database_snapshot 2>/dev/null)"; then
  IFS='|' read -r _ latest_database_epoch backup_evidence_status <<< "$verified_backup"
  backup_verified="true"
  backup_age_minutes="$(((now_epoch - latest_database_epoch) / 60))"
  if (( backup_age_minutes < 0 )); then backup_age_minutes=0; fi
fi
rpo_met="false"
if [[ "$backup_verified" == "true" ]] && (( backup_age_minutes <= NEG_BACKUP_RPO_MINUTES )); then
  rpo_met="true"
fi

restore_evidence_snapshots="$(restic snapshots --json --tag "$country_tag,$deployment_tag,kind:restore-evidence")"
restore_evidence_status="missing"
restore_age_hours="999999"
restore_drill_met="false"
if jq -e 'length > 0' <<< "$restore_evidence_snapshots" >/dev/null; then
  restore_evidence_id="$(jq -er 'sort_by(.time) | last | .short_id' <<< "$restore_evidence_snapshots")"
  restore_evidence_epoch="$(jq -er 'sort_by(.time) | last | .time | sub("\\.[0-9]+Z$"; "Z") | fromdateiso8601' <<< "$restore_evidence_snapshots")"
  restore_age_hours="$(((now_epoch - restore_evidence_epoch) / 3600))"
  if (( restore_age_hours < 0 )); then restore_age_hours=0; fi
  restore_evidence="$(restic dump "$restore_evidence_id" restore-evidence.json)"
  restore_evidence_status="$(jq -er '.status' <<< "$restore_evidence")"
  restore_evidence_valid="$(jq -r --arg country "$NEG_BACKUP_COUNTRY_CODE" \
    --arg deployment "$NEG_BACKUP_DEPLOYMENT_ID" \
    --arg restore_database "neg_${NEG_BACKUP_COUNTRY_CODE,,}_${NEG_BACKUP_DEPLOYMENT_ID//-/_}_restore" \
    '.status == "passed" and .countryCode == $country and .deploymentId == $deployment and .restoreDatabaseIdentity == $restore_database and .rpoMet == true and .rtoMet == true' \
    <<< "$restore_evidence")"
  if [[ "$restore_evidence_status" == "passed" && "$restore_evidence_valid" == "true" \
    && "$restore_age_hours" -le "$NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS" ]]; then
    restore_drill_met="true"
  fi
fi

status="healthy"
if [[ "$rpo_met" != "true" || "$backup_verified" != "true" || "$restore_drill_met" != "true" ]]; then
  status="unhealthy"
fi

jq -n \
  --arg status "$status" \
  --arg countryCode "$NEG_BACKUP_COUNTRY_CODE" \
  --arg deploymentId "$NEG_BACKUP_DEPLOYMENT_ID" \
  --arg backupEvidenceStatus "$backup_evidence_status" \
  --arg restoreDrillStatus "$restore_evidence_status" \
  --argjson latestBackupAgeMinutes "$backup_age_minutes" \
  --argjson rpoTargetMinutes "$NEG_BACKUP_RPO_MINUTES" \
  --argjson rpoMet "$rpo_met" \
  --argjson backupSnapshotVerified "$backup_verified" \
  --argjson latestRestoreDrillAgeHours "$restore_age_hours" \
  --argjson restoreDrillMaxAgeHours "${NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS:-192}" \
  --argjson restoreDrillMet "$restore_drill_met" \
  '{status:$status,countryCode:$countryCode,deploymentId:$deploymentId,latestBackupAgeMinutes:$latestBackupAgeMinutes,rpoTargetMinutes:$rpoTargetMinutes,rpoMet:$rpoMet,backupEvidenceStatus:$backupEvidenceStatus,backupSnapshotVerified:$backupSnapshotVerified,latestRestoreDrillAgeHours:$latestRestoreDrillAgeHours,restoreDrillMaxAgeHours:$restoreDrillMaxAgeHours,restoreDrillStatus:$restoreDrillStatus,restoreDrillMet:$restoreDrillMet}'

[[ "$status" == "healthy" ]] || neg_backup_fail "Backup freshness, archive verification, or restore-drill evidence is missing, stale, or failed."
