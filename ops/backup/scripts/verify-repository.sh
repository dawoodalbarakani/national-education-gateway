#!/usr/bin/env bash
set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck disable=SC1091
source "$SCRIPT_DIR/common.sh"

neg_backup_validate_repository_identity
neg_backup_require_tools restic jq
neg_backup_latest_verified_database_snapshot >/dev/null
subset="${NEG_BACKUP_VERIFY_DATA_SUBSET:-5%}"
[[ "$subset" =~ ^([1-9][0-9]?%|[1-9][0-9]?/[1-9][0-9]?)$ ]] || neg_backup_fail "NEG_BACKUP_VERIFY_DATA_SUBSET must be a percentage or fraction, such as 5% or 1/5."
restic check --read-data-subset="$subset"
printf '{"status":"repository_integrity_verified","countryCode":"%s","deploymentId":"%s"}\n' \
  "$NEG_BACKUP_COUNTRY_CODE" "$NEG_BACKUP_DEPLOYMENT_ID"
