#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_repository_identity
neg_backup_validate_restore_database_config
neg_backup_require_tools restic psql pg_restore jq
[[ "${NEG_RESTORE_ALLOW_RESET:-false}" == "true" ]] || neg_backup_fail "Set NEG_RESTORE_ALLOW_RESET=true only for the dedicated disposable restore database." || exit 1

started_epoch="$(date -u +%s)"
started_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
completed_at=""
snapshot_id=""
snapshot_age_minutes="0"
migration_count="0"
rls_table_count="0"
rls_policy_count="0"
country_profile_count="0"
rpo_met="false"
rto_met="false"
restore_status="failed"
restore_failure_reason=""
evidence_file=""

finish() {
  local original_exit_code="$1"
  trap - EXIT
  local completed_epoch duration_seconds
  completed_epoch="$(date -u +%s)"
  completed_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  duration_seconds="$((completed_epoch - started_epoch))"
  if (( duration_seconds <= NEG_BACKUP_RTO_MINUTES * 60 )); then rto_met="true"; else rto_met="false"; fi
  if (( original_exit_code == 0 )) && [[ "$rpo_met" == "true" && "$rto_met" == "true" ]]; then
    restore_status="passed"
  else
    restore_status="failed"
    if [[ -z "$restore_failure_reason" ]]; then
      restore_failure_reason="${NEG_BACKUP_ERROR_MESSAGE:-restore_drill_did_not_meet_recovery_objectives}"
    fi
  fi

  evidence_file="$(mktemp)"
  jq -n \
    --arg status "$restore_status" \
    --arg failureReason "$restore_failure_reason" \
    --arg countryCode "$NEG_BACKUP_COUNTRY_CODE" \
    --arg deploymentId "$NEG_BACKUP_DEPLOYMENT_ID" \
    --arg sourceDatabaseIdentity "$NEG_BACKUP_DATABASE_NAME" \
    --arg restoreDatabaseIdentity "$NEG_RESTORE_DATABASE_NAME" \
    --arg snapshotId "$snapshot_id" \
    --arg startedAt "$started_at" \
    --arg completedAt "$completed_at" \
    --argjson snapshotAgeMinutes "$snapshot_age_minutes" \
    --argjson rpoTargetMinutes "$NEG_BACKUP_RPO_MINUTES" \
    --argjson rtoTargetMinutes "$NEG_BACKUP_RTO_MINUTES" \
    --argjson durationSeconds "$duration_seconds" \
    --argjson rpoMet "$rpo_met" \
    --argjson rtoMet "$rto_met" \
    --argjson migrationCount "$migration_count" \
    --argjson rlsProtectedTableCount "$rls_table_count" \
    --argjson rlsPolicyCount "$rls_policy_count" \
    --argjson countryProfileCount "$country_profile_count" \
    '{status:$status,failureReason:$failureReason,countryCode:$countryCode,deploymentId:$deploymentId,sourceDatabaseIdentity:$sourceDatabaseIdentity,restoreDatabaseIdentity:$restoreDatabaseIdentity,snapshotId:$snapshotId,startedAt:$startedAt,completedAt:$completedAt,snapshotAgeMinutes:$snapshotAgeMinutes,rpoTargetMinutes:$rpoTargetMinutes,rtoTargetMinutes:$rtoTargetMinutes,durationSeconds:$durationSeconds,rpoMet:$rpoMet,rtoMet:$rtoMet,migrationCount:$migrationCount,rlsProtectedTableCount:$rlsProtectedTableCount,rlsPolicyCount:$rlsPolicyCount,countryProfileCount:$countryProfileCount}' \
    > "$evidence_file"

  if restic backup --group-by host,tags,paths --stdin --stdin-filename "restore-evidence.json" \
      --host "neg-${NEG_BACKUP_COUNTRY_CODE,,}-${NEG_BACKUP_DEPLOYMENT_ID}" \
      --tag "country:$NEG_BACKUP_COUNTRY_CODE" \
      --tag "deployment:$NEG_BACKUP_DEPLOYMENT_ID" \
      --tag "kind:restore-evidence" \
      < "$evidence_file" >/dev/null; then
    cat "$evidence_file"
  else
    printf 'NEG_BACKUP_ERROR: Restore evidence could not be stored in the encrypted repository.\n' >&2
    original_exit_code=1
  fi

  rm -f -- "$evidence_file"
  neg_backup_cleanup
  if (( original_exit_code != 0 )) || [[ "$restore_status" != "passed" ]]; then exit 1; fi
  exit 0
}
trap 'finish "$?"' EXIT

verified_backup="$(neg_backup_latest_verified_database_snapshot)"
IFS='|' read -r snapshot_id snapshot_epoch _ <<< "$verified_backup"
now_epoch="$(date -u +%s)"
snapshot_age_minutes="$(((now_epoch - snapshot_epoch) / 60))"
if (( snapshot_age_minutes < 0 )); then snapshot_age_minutes=0; fi
if (( snapshot_age_minutes <= NEG_BACKUP_RPO_MINUTES )); then rpo_met="true"; fi

neg_backup_configure_restore_database
neg_backup_assert_restore_database

other_schema_count="$(psql -XAt -v ON_ERROR_STOP=1 -c \
  "SELECT count(*) FROM pg_namespace WHERE nspname NOT IN ('pg_catalog', 'information_schema', 'public') AND nspname !~ '^pg_';")"
[[ "$other_schema_count" == "0" ]] || neg_backup_fail "Restore target contains unexpected non-system schemas; refusing to reset it." || exit 1

# The target database and owner have already been verified against the exact _restore identity.
# Reset only its public schema; production database identities are rejected above.
psql -v ON_ERROR_STOP=1 -c 'DROP SCHEMA IF EXISTS public CASCADE; CREATE SCHEMA public AUTHORIZATION CURRENT_USER;'
restic dump "$snapshot_id" database.dump \
  | pg_restore --clean --if-exists --single-transaction --exit-on-error --no-owner --no-acl --dbname="$PGDATABASE"

migration_count="$(psql -XAt -v ON_ERROR_STOP=1 -c 'SELECT count(*) FROM "__EFMigrationsHistory";')"
country_profile_count="$(psql -XAt -v ON_ERROR_STOP=1 -c \
  "SELECT count(*) FROM \"CountryDeploymentProfiles\" WHERE \"CountryCode\" = '$NEG_BACKUP_COUNTRY_CODE' AND \"Status\" = 1;")"
rls_table_count="$(psql -XAt -v ON_ERROR_STOP=1 -c \
  "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r','p') AND c.relrowsecurity AND c.relforcerowsecurity;")"
rls_policy_count="$(psql -XAt -v ON_ERROR_STOP=1 -c \
  "SELECT count(*) FROM pg_policies WHERE schemaname = 'public';")"

(( migration_count > 0 )) || neg_backup_fail "Restored database has no EF migration history." || exit 1
[[ "$country_profile_count" == "1" ]] || neg_backup_fail "Restored country deployment profile does not match the backup deployment." || exit 1
(( rls_table_count > 0 && rls_policy_count > 0 )) || neg_backup_fail "Restored database is missing forced row-level security tables or policies." || exit 1
[[ "$rpo_met" == "true" ]] || neg_backup_fail "Latest backup age exceeds the configured RPO." || exit 1

# RTO is evaluated in the EXIT evidence handler after all verification queries complete.
