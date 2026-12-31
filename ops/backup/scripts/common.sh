#!/usr/bin/env bash

neg_backup_fail() {
  # The restore-drill EXIT handler records this value in encrypted evidence.
  # shellcheck disable=SC2034
  NEG_BACKUP_ERROR_MESSAGE="$*"
  printf 'NEG_BACKUP_ERROR: %s\n' "$*" >&2
  return 1
}

neg_backup_require_value() {
  local name="$1"
  local value="${!name:-}"
  [[ -n "$value" ]] || neg_backup_fail "$name is required."
}

neg_backup_require_positive_integer() {
  local name="$1"
  local value="${!name:-}"
  [[ "$value" =~ ^[1-9][0-9]{0,5}$ ]] || neg_backup_fail "$name must be a positive integer no greater than 999999."
}

neg_backup_validate_repository_identity() {
  neg_backup_require_value NEG_BACKUP_COUNTRY_CODE || return
  neg_backup_require_value NEG_BACKUP_DEPLOYMENT_ID || return
  neg_backup_require_value NEG_BACKUP_DATABASE_NAME || return
  neg_backup_require_value NEG_BACKUP_DATABASE_USER || return
  neg_backup_require_value RESTIC_REPOSITORY || return
  neg_backup_require_value RESTIC_PASSWORD_FILE || return

  local country_code="$NEG_BACKUP_COUNTRY_CODE"
  local country_lower="${country_code,,}"
  local deployment_id="$NEG_BACKUP_DEPLOYMENT_ID"
  local deployment_db="${deployment_id//-/_}"
  local database_identity="neg_${country_lower}_${deployment_db}"
  local backup_user_identity="${database_identity}_backup"
  local namespace_path="/neg/${country_lower}/${deployment_id}"
  local namespace_slug="neg-${country_lower}-${deployment_id}"

  [[ "$country_code" =~ ^[A-Z]{2}$ ]] || neg_backup_fail "NEG_BACKUP_COUNTRY_CODE must be an uppercase ISO alpha-2 code." || return
  [[ "$deployment_id" =~ ^[a-z0-9][a-z0-9-]{1,31}$ ]] || neg_backup_fail "NEG_BACKUP_DEPLOYMENT_ID must be a lowercase deployment slug." || return
  [[ "$NEG_BACKUP_DATABASE_NAME" == "$database_identity" ]] || neg_backup_fail "Backup database name must be $database_identity." || return
  [[ "$NEG_BACKUP_DATABASE_USER" == "$backup_user_identity" ]] || neg_backup_fail "Backup database user must be $backup_user_identity." || return

  case "$RESTIC_REPOSITORY" in
    s3:*|rest:*|sftp:*) ;;
    *) neg_backup_fail "RESTIC_REPOSITORY must use an off-site s3:, rest:, or sftp: backend." || return ;;
  esac
  case "$RESTIC_REPOSITORY" in
    *"$namespace_path"|*"$namespace_path/"*|*"/$namespace_slug"|*"/$namespace_slug/"*) ;;
    *) neg_backup_fail "RESTIC_REPOSITORY must be scoped to $namespace_path." || return ;;
  esac

  [[ "$RESTIC_PASSWORD_FILE" == /* ]] || neg_backup_fail "RESTIC_PASSWORD_FILE must be an absolute mounted secret path." || return
  [[ "$(basename "$RESTIC_PASSWORD_FILE")" == "neg_${country_lower}_${deployment_db}"* ]] || neg_backup_fail "RESTIC_PASSWORD_FILE must be unique to this country and deployment." || return
  [[ -s "$RESTIC_PASSWORD_FILE" ]] || neg_backup_fail "RESTIC_PASSWORD_FILE must exist and be non-empty." || return

  : "${NEG_BACKUP_RPO_MINUTES:=60}"
  : "${NEG_BACKUP_RTO_MINUTES:=240}"
  : "${NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS:=192}"
  : "${NEG_BACKUP_RETENTION_HOURLY:=48}"
  : "${NEG_BACKUP_RETENTION_DAILY:=35}"
  : "${NEG_BACKUP_RETENTION_WEEKLY:=12}"
  : "${NEG_BACKUP_RETENTION_MONTHLY:=12}"
  : "${NEG_BACKUP_RETENTION_YEARLY:=5}"
  : "${NEG_BACKUP_SSLMODE:=verify-full}"

  export NEG_BACKUP_RPO_MINUTES NEG_BACKUP_RTO_MINUTES NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS
  export NEG_BACKUP_RETENTION_HOURLY NEG_BACKUP_RETENTION_DAILY
  export NEG_BACKUP_RETENTION_WEEKLY NEG_BACKUP_RETENTION_MONTHLY NEG_BACKUP_RETENTION_YEARLY
  export NEG_BACKUP_SSLMODE

  neg_backup_require_positive_integer NEG_BACKUP_RPO_MINUTES || return
  neg_backup_require_positive_integer NEG_BACKUP_RTO_MINUTES || return
  neg_backup_require_positive_integer NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS || return
  neg_backup_require_positive_integer NEG_BACKUP_RETENTION_HOURLY || return
  neg_backup_require_positive_integer NEG_BACKUP_RETENTION_DAILY || return
  neg_backup_require_positive_integer NEG_BACKUP_RETENTION_WEEKLY || return
  neg_backup_require_positive_integer NEG_BACKUP_RETENTION_MONTHLY || return
  neg_backup_require_positive_integer NEG_BACKUP_RETENTION_YEARLY || return
  case "$NEG_BACKUP_SSLMODE" in
    verify-full|verify-ca|require) ;;
    *) neg_backup_fail "NEG_BACKUP_SSLMODE must be verify-full, verify-ca, or require." || return ;;
  esac
}

neg_backup_validate_source_database_config() {
  neg_backup_require_value NEG_BACKUP_DATABASE_HOST || return
  neg_backup_require_value NEG_BACKUP_DATABASE_PORT || return
  neg_backup_require_value NEG_BACKUP_DATABASE_PASSWORD_FILE || return
  [[ "$NEG_BACKUP_DATABASE_PORT" =~ ^[1-9][0-9]{0,4}$ ]] || neg_backup_fail "NEG_BACKUP_DATABASE_PORT must be a valid TCP port." || return
  (( NEG_BACKUP_DATABASE_PORT <= 65535 )) || neg_backup_fail "NEG_BACKUP_DATABASE_PORT must not exceed 65535." || return
  [[ "$NEG_BACKUP_DATABASE_PASSWORD_FILE" == /* ]] || neg_backup_fail "NEG_BACKUP_DATABASE_PASSWORD_FILE must be an absolute mounted secret path." || return
  [[ "$(basename "$NEG_BACKUP_DATABASE_PASSWORD_FILE")" == "neg_${NEG_BACKUP_COUNTRY_CODE,,}_${NEG_BACKUP_DEPLOYMENT_ID//-/_}"* ]] || neg_backup_fail "Database password file must be unique to this country and deployment." || return
  [[ -s "$NEG_BACKUP_DATABASE_PASSWORD_FILE" ]] || neg_backup_fail "NEG_BACKUP_DATABASE_PASSWORD_FILE must exist and be non-empty." || return
  [[ "$NEG_BACKUP_DATABASE_PASSWORD_FILE" != "$RESTIC_PASSWORD_FILE" ]] || neg_backup_fail "Database and repository encryption passwords must use separate secret files." || return
  if cmp -s "$NEG_BACKUP_DATABASE_PASSWORD_FILE" "$RESTIC_PASSWORD_FILE"; then
    neg_backup_fail "Database and repository encryption passwords must not be reused."
    return 1
  fi
}

neg_backup_validate_static() {
  neg_backup_validate_repository_identity || return
  neg_backup_validate_source_database_config || return
}

neg_backup_validate_restore_database_config() {
  neg_backup_require_value NEG_BACKUP_DATABASE_HOST || return
  neg_backup_require_value NEG_BACKUP_DATABASE_PORT || return
  neg_backup_require_value NEG_RESTORE_DATABASE_HOST || return
  neg_backup_require_value NEG_RESTORE_DATABASE_PORT || return
  neg_backup_require_value NEG_RESTORE_DATABASE_NAME || return
  neg_backup_require_value NEG_RESTORE_DATABASE_USER || return
  neg_backup_require_value NEG_RESTORE_DATABASE_PASSWORD_FILE || return

  local country_lower="${NEG_BACKUP_COUNTRY_CODE,,}"
  local deployment_db="${NEG_BACKUP_DEPLOYMENT_ID//-/_}"
  local expected_restore_identity="neg_${country_lower}_${deployment_db}_restore"

  [[ "$NEG_BACKUP_DATABASE_PORT" =~ ^[1-9][0-9]{0,4}$ ]] || neg_backup_fail "NEG_BACKUP_DATABASE_PORT must be a valid TCP port." || return
  (( NEG_BACKUP_DATABASE_PORT <= 65535 )) || neg_backup_fail "NEG_BACKUP_DATABASE_PORT must not exceed 65535." || return
  [[ "$NEG_RESTORE_DATABASE_PORT" =~ ^[1-9][0-9]{0,4}$ ]] || neg_backup_fail "NEG_RESTORE_DATABASE_PORT must be a valid TCP port." || return
  (( NEG_RESTORE_DATABASE_PORT <= 65535 )) || neg_backup_fail "NEG_RESTORE_DATABASE_PORT must not exceed 65535." || return
  if [[ "${NEG_RESTORE_DATABASE_HOST,,}" == "${NEG_BACKUP_DATABASE_HOST,,}" && "$NEG_RESTORE_DATABASE_PORT" == "$NEG_BACKUP_DATABASE_PORT" ]]; then
    neg_backup_fail "Restore verification must use a separate PostgreSQL service from the production database."
    return 1
  fi
  [[ "$NEG_RESTORE_DATABASE_NAME" == "$expected_restore_identity" ]] || neg_backup_fail "Restore database must be $expected_restore_identity." || return
  [[ "$NEG_RESTORE_DATABASE_USER" == "$expected_restore_identity" ]] || neg_backup_fail "Restore database user must be $expected_restore_identity." || return
  [[ "$NEG_RESTORE_DATABASE_PASSWORD_FILE" == /* ]] || neg_backup_fail "NEG_RESTORE_DATABASE_PASSWORD_FILE must be an absolute mounted secret path." || return
  [[ "$(basename "$NEG_RESTORE_DATABASE_PASSWORD_FILE")" == "neg_${country_lower}_${deployment_db}"* ]] || neg_backup_fail "Restore password file must be unique to this country and deployment." || return
  [[ -s "$NEG_RESTORE_DATABASE_PASSWORD_FILE" ]] || neg_backup_fail "NEG_RESTORE_DATABASE_PASSWORD_FILE must exist and be non-empty." || return
  [[ "$NEG_RESTORE_DATABASE_PASSWORD_FILE" != "$RESTIC_PASSWORD_FILE" ]] || neg_backup_fail "Restore database and repository encryption passwords must use separate secret files." || return
  if cmp -s "$NEG_RESTORE_DATABASE_PASSWORD_FILE" "$RESTIC_PASSWORD_FILE"; then
    neg_backup_fail "Restore database and repository encryption passwords must not be reused."
    return 1
  fi
  : "${NEG_RESTORE_SSLMODE:=$NEG_BACKUP_SSLMODE}"
  case "$NEG_RESTORE_SSLMODE" in
    verify-full|verify-ca|require) ;;
    *) neg_backup_fail "NEG_RESTORE_SSLMODE must be verify-full, verify-ca, or require." || return ;;
  esac
  export NEG_RESTORE_SSLMODE
}

neg_backup_pgpass_escape() {
  local value="$1"
  value="${value//\\/\\\\}"
  value="${value//:/\\:}"
  printf '%s' "$value"
}

neg_backup_setup_pgpass() {
  local password_file="$1"
  local host="$2"
  local port="$3"
  local database="$4"
  local user="$5"
  local password
  password="$(cat "$password_file")"
  [[ -n "$password" ]] || neg_backup_fail "Database password secret is empty." || return
  [[ "$password" != *$'\n'* && "$password" != *$'\r'* ]] || neg_backup_fail "Database password secrets must be a single line." || return

  local pgpass_file
  if [[ -d /dev/shm && -w /dev/shm ]]; then
    pgpass_file="$(mktemp /dev/shm/neg-pgpass.XXXXXX)"
  else
    pgpass_file="$(mktemp)"
  fi
  chmod 0600 "$pgpass_file"
  printf '%s:%s:%s:%s:%s\n' \
    "$(neg_backup_pgpass_escape "$host")" \
    "$(neg_backup_pgpass_escape "$port")" \
    "$(neg_backup_pgpass_escape "$database")" \
    "$(neg_backup_pgpass_escape "$user")" \
    "$(neg_backup_pgpass_escape "$password")" > "$pgpass_file"
  unset password
  export PGPASSFILE="$pgpass_file"
  NEG_BACKUP_PGPASS_FILE="$pgpass_file"
}

neg_backup_cleanup() {
  if [[ -n "${NEG_BACKUP_PGPASS_FILE:-}" && -f "$NEG_BACKUP_PGPASS_FILE" ]]; then
    rm -f -- "$NEG_BACKUP_PGPASS_FILE"
  fi
  unset PGPASSFILE NEG_BACKUP_PGPASS_FILE
}

neg_backup_configure_source_database() {
  export PGHOST="$NEG_BACKUP_DATABASE_HOST"
  export PGPORT="$NEG_BACKUP_DATABASE_PORT"
  export PGDATABASE="$NEG_BACKUP_DATABASE_NAME"
  export PGUSER="$NEG_BACKUP_DATABASE_USER"
  export PGSSLMODE="$NEG_BACKUP_SSLMODE"
  export PGCONNECT_TIMEOUT="${NEG_BACKUP_CONNECT_TIMEOUT_SECONDS:-10}"
  neg_backup_setup_pgpass "$NEG_BACKUP_DATABASE_PASSWORD_FILE" "$PGHOST" "$PGPORT" "$PGDATABASE" "$PGUSER"
}

neg_backup_assert_source_database() {
  local query identity
  query="$(cat <<'SQL'
SELECT
  current_database(),
  current_user,
  r.rolbypassrls::text,
  r.rolsuper::text,
  r.rolcreaterole::text,
  r.rolcreatedb::text,
  r.rolreplication::text,
  pg_has_role(current_user, 'pg_read_all_data', 'USAGE')::text,
  (NOT pg_has_role(current_user, 'pg_write_all_data', 'member')
    AND NOT pg_has_role(current_user, 'pg_read_server_files', 'member')
    AND NOT pg_has_role(current_user, 'pg_write_server_files', 'member')
    AND NOT pg_has_role(current_user, 'pg_execute_server_program', 'member'))::text,
  (NOT EXISTS (
    SELECT 1
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')
      AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
      AND (has_table_privilege(current_user, c.oid, 'INSERT')
        OR has_table_privilege(current_user, c.oid, 'UPDATE')
        OR has_table_privilege(current_user, c.oid, 'DELETE')
        OR has_table_privilege(current_user, c.oid, 'TRUNCATE')
        OR has_table_privilege(current_user, c.oid, 'REFERENCES')
        OR has_table_privilege(current_user, c.oid, 'TRIGGER'))))::text,
  (NOT EXISTS (
    SELECT 1
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')
      AND c.relkind = 'S'
      AND has_sequence_privilege(current_user, c.oid, 'UPDATE')))::text,
  (NOT EXISTS (
    SELECT 1
    FROM pg_namespace n
    WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')
      AND has_schema_privilege(current_user, n.oid, 'CREATE')))::text,
  (NOT has_database_privilege(current_user, current_database(), 'CREATE'))::text,
  (pg_get_userbyid(d.datdba) <> current_user)::text
FROM pg_roles r
CROSS JOIN pg_database d
WHERE r.rolname = current_user
  AND d.datname = current_database();
SQL
)"
  identity="$(psql -XAt -F '|' -v ON_ERROR_STOP=1 -c "$query")"
  local actual_database actual_user bypass_rls is_superuser can_create_role can_create_database can_replicate can_read_all_data no_dangerous_memberships no_table_writes no_sequence_writes no_schema_create no_database_create not_database_owner
  IFS='|' read -r actual_database actual_user bypass_rls is_superuser can_create_role can_create_database can_replicate can_read_all_data no_dangerous_memberships no_table_writes no_sequence_writes no_schema_create no_database_create not_database_owner <<< "$identity"
  [[ "$actual_database" == "$NEG_BACKUP_DATABASE_NAME" ]] || neg_backup_fail "Connected backup database identity does not match the country deployment." || return
  [[ "$actual_user" == "$NEG_BACKUP_DATABASE_USER" ]] || neg_backup_fail "Connected backup role does not match the country deployment." || return
  if [[ "$bypass_rls" != "true" || "$is_superuser" != "false" || "$can_create_role" != "false" || "$can_create_database" != "false" \
    || "$can_replicate" != "false" || "$can_read_all_data" != "true" || "$no_dangerous_memberships" != "true" \
    || "$no_table_writes" != "true" || "$no_sequence_writes" != "true" || "$no_schema_create" != "true" \
    || "$no_database_create" != "true" || "$not_database_owner" != "true" ]]; then
    neg_backup_fail "Backup role privilege audit failed (BYPASSRLS=$bypass_rls; SUPERUSER=$is_superuser; CREATEROLE=$can_create_role; CREATEDB=$can_create_database; REPLICATION=$can_replicate; PG_READ_ALL_DATA=$can_read_all_data; NO_ELEVATED_MEMBERSHIPS=$no_dangerous_memberships; NO_TABLE_WRITES=$no_table_writes; NO_SEQUENCE_WRITES=$no_sequence_writes; NO_SCHEMA_CREATE=$no_schema_create; NO_DATABASE_CREATE=$no_database_create; NOT_DATABASE_OWNER=$not_database_owner)."
    return
  fi
}

neg_backup_configure_restore_database() {
  export PGHOST="$NEG_RESTORE_DATABASE_HOST"
  export PGPORT="$NEG_RESTORE_DATABASE_PORT"
  export PGDATABASE="$NEG_RESTORE_DATABASE_NAME"
  export PGUSER="$NEG_RESTORE_DATABASE_USER"
  export PGSSLMODE="${NEG_RESTORE_SSLMODE:-$NEG_BACKUP_SSLMODE}"
  export PGCONNECT_TIMEOUT="${NEG_RESTORE_CONNECT_TIMEOUT_SECONDS:-10}"
  neg_backup_setup_pgpass "$NEG_RESTORE_DATABASE_PASSWORD_FILE" "$PGHOST" "$PGPORT" "$PGDATABASE" "$PGUSER"
}

neg_backup_assert_restore_database() {
  local identity
  identity="$(psql -XAt -F '|' -v ON_ERROR_STOP=1 -c \
    "SELECT current_database(), current_user, pg_get_userbyid(datdba), rolsuper::text, rolcreaterole::text, rolcreatedb::text, rolbypassrls::text, rolreplication::text FROM pg_database JOIN pg_roles ON rolname = current_user WHERE datname = current_database();")"
  local actual_database actual_user database_owner is_superuser can_create_role can_create_database bypass_rls can_replicate
  IFS='|' read -r actual_database actual_user database_owner is_superuser can_create_role can_create_database bypass_rls can_replicate <<< "$identity"
  [[ "$actual_database" == "$NEG_RESTORE_DATABASE_NAME" ]] || neg_backup_fail "Connected restore database identity does not match the country deployment." || return
  [[ "$actual_user" == "$NEG_RESTORE_DATABASE_USER" && "$database_owner" == "$actual_user" ]] || neg_backup_fail "Restore role must own only the dedicated country restore database." || return
  [[ "$is_superuser" == "false" && "$can_create_role" == "false" && "$can_create_database" == "false" && "$bypass_rls" == "true" && "$can_replicate" == "false" ]] \
    || neg_backup_fail "Restore role must have BYPASSRLS for complete pg_restore but must not be superuser, replication, or have role/database creation privileges." || return
}

neg_backup_latest_verified_database_snapshot() {
  local country_tag="country:$NEG_BACKUP_COUNTRY_CODE"
  local deployment_tag="deployment:$NEG_BACKUP_DEPLOYMENT_ID"
  local country_lower="${NEG_BACKUP_COUNTRY_CODE,,}"
  local deployment_db="${NEG_BACKUP_DEPLOYMENT_ID//-/_}"
  local expected_database_identity="neg_${country_lower}_${deployment_db}"
  local evidence_snapshots evidence_snapshot_id evidence_json evidence_status evidence_country evidence_deployment evidence_database archive_verified source_hash readback_hash snapshot_id database_snapshots snapshot_time snapshot_epoch

  evidence_snapshots="$(restic snapshots --json --tag "$country_tag,$deployment_tag,kind:backup-evidence")" \
    || { neg_backup_fail "Unable to list backup evidence snapshots."; return 1; }
  evidence_snapshot_id="$(jq -er 'if length == 0 then error("no backup evidence snapshots") else sort_by(.time) | last | .short_id end' <<< "$evidence_snapshots")" \
    || { neg_backup_fail "No valid backup evidence snapshot is available."; return 1; }
  evidence_json="$(restic dump "$evidence_snapshot_id" backup-evidence.json)" \
    || { neg_backup_fail "Latest backup evidence cannot be read from the encrypted repository."; return 1; }
  evidence_status="$(jq -er '.status' <<< "$evidence_json")" \
    || { neg_backup_fail "Latest backup evidence is not valid JSON."; return 1; }
  evidence_country="$(jq -er '.countryCode' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing its country identity."; return 1; }
  evidence_deployment="$(jq -er '.deploymentId' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing its deployment identity."; return 1; }
  evidence_database="$(jq -er '.databaseIdentity' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing its database identity."; return 1; }
  archive_verified="$(jq -r '.archiveReadbackVerified' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing its archive readback result."; return 1; }
  source_hash="$(jq -er '.sourceArchiveSha256' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing the source archive digest."; return 1; }
  readback_hash="$(jq -er '.readbackArchiveSha256' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence is missing the readback archive digest."; return 1; }

  [[ "$evidence_status" == "verified" && "$evidence_country" == "$NEG_BACKUP_COUNTRY_CODE" \
    && "$evidence_deployment" == "$NEG_BACKUP_DEPLOYMENT_ID" \
    && "$evidence_database" == "$expected_database_identity" && "$archive_verified" == "true" \
    && "$source_hash" =~ ^[a-f0-9]{64}$ && "$readback_hash" == "$source_hash" ]] \
    || { neg_backup_fail "Latest backup evidence does not verify this country's database snapshot and full archive readback digest."; return 1; }
  snapshot_id="$(jq -er '.snapshotId' <<< "$evidence_json")" \
    || { neg_backup_fail "Backup evidence does not identify a database snapshot."; return 1; }

  database_snapshots="$(restic snapshots --json --tag "$country_tag,$deployment_tag,kind:database")" \
    || { neg_backup_fail "Unable to list database snapshots in the encrypted repository."; return 1; }
  snapshot_time="$(jq -er --arg id "$snapshot_id" '[.[] | select(.id == $id or .short_id == $id)] | if length == 1 then .[0].time else error("verified evidence references a missing database snapshot") end' <<< "$database_snapshots")" \
    || { neg_backup_fail "Verified evidence references a missing or ambiguous database snapshot."; return 1; }
  snapshot_epoch="$(jq -nr --arg time "$snapshot_time" '$time | sub("\\.[0-9]+Z$"; "Z") | fromdateiso8601')" \
    || { neg_backup_fail "Database snapshot timestamp cannot be parsed."; return 1; }
  printf '%s|%s|%s\n' "$snapshot_id" "$snapshot_epoch" "$evidence_status"
}

neg_backup_require_tools() {
  local tool
  for tool in "$@"; do
    command -v "$tool" >/dev/null 2>&1 || neg_backup_fail "Required backup tool is missing: $tool." || return
  done
}
