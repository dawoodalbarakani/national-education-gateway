# NEG-027 — Backup and disaster recovery

This runbook applies independently to every country and deployment ID. It does not create a shared national or cross-country backup repository. A country's backup repository, encryption password, database credentials, object-store credentials, and restore target must remain inside that deployment's security boundary.

## Recovery objectives

The default operational baseline is:

| Objective | Target | Enforcement |
|---|---:|---|
| Recovery Point Objective (RPO) | **60 minutes** | Hourly encrypted database snapshots; `health-check.sh` verifies the newest snapshot has matching archive-readback evidence and is within the configured RPO. |
| Recovery Time Objective (RTO) | **240 minutes** | `restore-drill.sh` measures database restore plus verification on a pre-provisioned isolated PostgreSQL target; `health-check.sh` also requires a successful drill no older than 192 hours by default. |

These are baseline targets, not a claim that an unconfigured deployment already meets them. Each country operations owner must provision and schedule the jobs, validate object-store throughput, and approve the targets. A country may choose stricter targets; relaxing either target requires documented risk acceptance. The RPO is measured from the latest successful database snapshot, not from the last job start. The 240-minute drill measurement excludes infrastructure provisioning, application deployment, and traffic cutover; the country incident exercise must measure and record those parts of end-to-end RTO separately.

## Architecture and security boundaries

- `ops/backup/Dockerfile` builds a dedicated PostgreSQL 17 client image containing `pg_dump`, `pg_restore`, `psql`, Restic, `jq`, and Bash. It does not contain the NEG API or application runtime credentials.
- `backup.sh` streams a custom-format `pg_dump` directly into Restic over an off-site `s3:`, `rest:`, or `sftp:` repository. It does not write a plaintext database archive to a container volume. Restic encrypts the archive and repository metadata before upload.
- Every repository path must include `/neg/{country}/{deploymentId}` (or the equivalent `neg-{country}-{deploymentId}` path segment). The Restic password file and database password file must be mounted as separate, deployment-specific secrets. The scripts reject path reuse, secret-file reuse, cross-country paths, and cross-deployment database identities.
- The backup role is intentionally separate from the API runtime and migration roles. It needs `BYPASSRLS` to capture all tenants despite forced RLS, and effective `pg_read_all_data` access to all application data. It must not own the database, have table/sequence write or schema-create privileges, be a superuser, or have `CREATEDB`, `CREATEROLE`, replication, server-file, server-program, or `pg_write_all_data` privileges. The script checks these constraints at connection time.
- The restore role is a separate, non-superuser `BYPASSRLS` role that owns only the disposable restore database on a separate PostgreSQL service. `pg_restore` disables row security by default and requires a role that can bypass RLS to restore all rows. The restore role must not have `CREATEDB` or `CREATEROLE` privileges and must have no production-database access. The restore script rejects a restore host/port matching production and checks the actual connected database, role, and database owner before it resets the target schema.
- Database passwords are read from mounted secret files into a temporary `PGPASSFILE` under `/dev/shm` (mode `0600`). Passwords are not passed as command-line arguments or written to backup evidence. The temporary file is removed on exit.
- `RESTIC_PASSWORD_FILE` must be stored separately from the database password and Data Protection certificate/password. Losing the Restic password makes the encrypted repository unrecoverable. Store it in a country/deployment-specific secret manager with an independently controlled recovery process.
- The S3-compatible object-store credentials must be restricted to this deployment's repository prefix. Prefer workload identity or a read/write-limited credentials file; never share a broad bucket credential across countries.
- Run the job container as its built-in non-root `postgres` user with no inbound ports. Restrict egress to the configured PostgreSQL service, off-site repository endpoint, and required identity/secret endpoints only.

## Repository and database identities

For a deployment with country code `YE` and deployment ID `production`, the expected identities are:

| Resource | Required identity |
|---|---|
| PostgreSQL database | `neg_ye_production` |
| Backup login role | `neg_ye_production_backup` |
| Restore database | `neg_ye_production_restore` |
| Restore owner/login role | `neg_ye_production_restore` |
| Restic repository namespace | `/neg/ye/production` |
| Restic password file basename | `neg_ye_production_*` |
| Database password file basename | `neg_ye_production_*` |
| Restore password file basename | `neg_ye_production_*` |

The scripts derive and validate these identities from `NEG_BACKUP_COUNTRY_CODE` and `NEG_BACKUP_DEPLOYMENT_ID`. Do not point two deployments at the same Restic namespace, database, password file, or restore database.

### PostgreSQL role provisioning

Provision the backup role through the database administration process, using a secret injected at deployment time (never a committed literal):

```sql
CREATE ROLE neg_ye_production_backup
  LOGIN PASSWORD '<injected-from-country-secret-manager>'
  NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION BYPASSRLS;
GRANT CONNECT ON DATABASE neg_ye_production TO neg_ye_production_backup;
GRANT pg_read_all_data TO neg_ye_production_backup;
```

The `pg_read_all_data` predefined role supplies read access; `BYPASSRLS` allows a complete logical dump across tenant policies. The backup runner verifies membership in `pg_read_all_data` as well as the role attributes before dumping. PostgreSQL documents that `pg_dump` sets `row_security` off by default and requires sufficient privileges to bypass row security ([PostgreSQL 17 `pg_dump`](https://www.postgresql.org/docs/17/app-pgdump.html)). Keep this login secret available only to the scheduled backup job. It must not be configured in the API, migration runner, frontend, or ordinary administrator sessions.

Create the disposable restore database and owner separately. The restore role must be `NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION BYPASSRLS` and own `neg_ye_production_restore` on a separate restore PostgreSQL service. `BYPASSRLS` is needed for `pg_restore` to load all rows: PostgreSQL documents that `pg_restore` sets `row_security` off by default and errors when the restoring role cannot bypass RLS ([PostgreSQL 17 `pg_restore`](https://www.postgresql.org/docs/17/app-pgrestore.html)). The isolated restore service and absence of production grants prevent this role from bypassing production tenant policies. It must not own or have write access to the production database. The restore script refuses any database or username that does not match the exact `_restore` identity.
Provision it on the isolated restore service, with a password secret separate from the production backup role:

```sql
CREATE ROLE neg_ye_production_restore
  LOGIN PASSWORD '<injected-from-country-restore-secret-manager>'
  NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION BYPASSRLS;
CREATE DATABASE neg_ye_production_restore OWNER neg_ye_production_restore;
```

Do not create this role or database on the production PostgreSQL service. The scheduled drill also checks that the configured restore host/port differs from production.

## Build and provision the backup job

Build the image from the repository root:

```bash
docker build --file ops/backup/Dockerfile --tag <private-registry>/neg-backup:<release> ops/backup
```

Push it to the private deployment registry and configure a Coolify scheduled-job service using that image. The default entrypoint runs `backup.sh`; override the command for the other scheduled tasks.

Required non-secret environment variables for the backup job:

```dotenv
NEG_BACKUP_COUNTRY_CODE=YE
NEG_BACKUP_DEPLOYMENT_ID=production
NEG_BACKUP_DATABASE_HOST=<private-postgres-host>
NEG_BACKUP_DATABASE_PORT=5432
NEG_BACKUP_DATABASE_NAME=neg_ye_production
NEG_BACKUP_DATABASE_USER=neg_ye_production_backup
NEG_BACKUP_DATABASE_PASSWORD_FILE=/run/secrets/neg_ye_production_database_password
RESTIC_REPOSITORY=s3:https://<private-object-store>/<bucket>/neg/ye/production
RESTIC_PASSWORD_FILE=/run/secrets/neg_ye_production_restic_password
NEG_BACKUP_SSLMODE=verify-full
NEG_BACKUP_RPO_MINUTES=60
NEG_BACKUP_RTO_MINUTES=240
NEG_BACKUP_RESTORE_DRILL_MAX_AGE_HOURS=192
```

Mount both password files read-only and ensure the container's `postgres` user can read them. Configure the object-store endpoint and scoped authentication using the provider's supported secret mechanism. `RESTIC_REPOSITORY` must be remote/off-site; local filesystem repositories are deliberately rejected. For private/self-signed PostgreSQL certificates, mount the appropriate CA certificate and set `PGSSLROOTCERT` rather than weakening TLS verification.

Initialize the repository once, using a one-off job/container with the same image, `RESTIC_REPOSITORY`, and read-only Restic password secret; override the image entrypoint with `restic init`:

```bash
restic init
```

Do not initialize a repository automatically during a scheduled backup: a misspelled path must fail closed rather than silently creating a new empty repository.

The backup and restore scripts use separate password-file variables. For a restore drill, also mount `NEG_RESTORE_DATABASE_PASSWORD_FILE` and configure `NEG_RESTORE_DATABASE_HOST`/`NEG_RESTORE_DATABASE_PORT` to a separate PostgreSQL service (not the production host/port), `NEG_RESTORE_DATABASE_NAME=neg_ye_production_restore`, and `NEG_RESTORE_DATABASE_USER=neg_ye_production_restore`. Set `NEG_RESTORE_ALLOW_RESET=true` only on the dedicated disposable restore job; the script resets that database's `public` schema before each drill.

## Coolify schedule

Use the same deployment-scoped image and Restic credentials for each job. Avoid overlapping Restic operations; schedule the retention and integrity jobs outside the hourly backup window.

| Command | Schedule | Purpose |
|---|---|---|
| Default entrypoint (`backup.sh`) | Every hour | Stream a custom-format PostgreSQL dump to encrypted Restic storage, read it back, verify it with `pg_restore --list`, and store encrypted JSON backup evidence. |
| `/usr/local/bin/neg-backup/health-check.sh` | Every 15 minutes | Verify the latest database snapshot matches encrypted archive-readback evidence, enforce RPO, and require a recent successful restore drill; exit non-zero when any check is stale or failed. Configure Coolify failure notifications to alert the country operations on-call on every non-zero result. |
| `/usr/local/bin/neg-backup/retention.sh` | Daily, outside the backup window | Apply retention and prune unreferenced encrypted data. |
| `/usr/local/bin/neg-backup/verify-repository.sh` | Weekly | Run `restic check --read-data-subset=5%` to sample repository integrity. |
| `/usr/local/bin/neg-backup/restore-drill.sh` | Weekly, on an isolated restore service | Restore the latest snapshot to the dedicated `_restore` database, verify schema/migrations/country profile/RLS, measure RPO/RTO, and store encrypted evidence. |

### Retention defaults

| Snapshot kind | Retention |
|---|---|
| Database | 48 hourly, 35 daily, 12 weekly, 12 monthly, 5 yearly |
| Backup evidence | 35 daily, 12 weekly, 12 monthly, 5 yearly |
| Restore-drill evidence | 90 daily, 52 weekly, 60 monthly, 5 yearly |

Override these with the `NEG_BACKUP_RETENTION_*` variables only after the country's data-retention and legal requirements are approved. Restic grouping includes host, tags, and paths so database snapshots and evidence are retained independently.

## Restore drill and evidence

`restore-drill.sh` is deliberately destructive only to the exact dedicated restore database. It requires `NEG_RESTORE_ALLOW_RESET=true`, checks that the connected database and role are `neg_{country}_{deployment}_restore`, verifies that the restore role owns the database and is not a superuser or role/database creator, and refuses unexpected non-system schemas. It then resets only `public`, streams the selected encrypted snapshot into `pg_restore`, and verifies:

- The EF Core `__EFMigrationsHistory` table exists and contains migrations.
- Exactly one active `CountryDeploymentProfile` row matches the configured country code.
- Restored public tables have both RLS enabled and `FORCE ROW LEVEL SECURITY`.
- RLS policies exist in the restored schema.
- The snapshot age meets the configured RPO and restore plus verification time meets the configured RTO.

The script's duration measures the database restore and verification phase only; it does not claim to measure infrastructure provisioning or traffic cutover. The script emits a JSON evidence record containing the country/deployment identifiers, source and restore database identities, Restic snapshot ID, timestamps, duration, snapshot age, RPO/RTO outcomes, migration count, RLS table/policy counts, and final status. It stores this evidence as a separate encrypted Restic snapshot tagged `kind:restore-evidence`. It never includes connection strings, passwords, user IDs, learner/staff records, or table contents.

A restore drill verifies database-level recovery and RLS metadata. Because the dump intentionally uses `--no-owner --no-acl` and does not carry cluster roles, recreate the country runtime and migration roles/grants from the approved deployment configuration before application smoke tests. Before declaring a country operational after a real disaster, run smoke tests with synthetic identities: privileged authentication/MFA, institution membership, a tenant-scoped read/write, and an explicit cross-tenant denial. Do not use production learner/staff identities in a drill.

## Incident recovery procedure

1. Declare the incident and freeze writes or isolate the affected deployment as appropriate. Do not disable RLS or elevate the normal runtime role.
2. Provision a clean PostgreSQL 17 recovery target in the same country security boundary, with the exact `_restore` identity and a separately provisioned restore secret.
3. Confirm the Restic repository namespace and password file for that country/deployment. Verify repository integrity with `verify-repository.sh` or `restic check` before restoring.
4. Restore the latest verified snapshot using the controlled restore workflow. Record the snapshot ID, age, measured duration, and verification evidence.
5. Verify migrations, country profile, RLS policies, and application smoke tests using synthetic identities.
6. Reconfigure the country deployment to the recovered database only after the deployment owner approves the cutover. Verify `/health/ready`, authentication, and tenant boundaries before restoring traffic.
7. Preserve the encrypted evidence and incident timeline. Rotate any credentials suspected of compromise; do not reuse the previous backup or database password files.

Only restore from the trusted, deployment-scoped NEG repository; PostgreSQL warns that restoring a dump executes SQL from the source database. Never run a restore drill against the production database. A backup repository without its Restic encryption password is not recoverable; maintain a separately controlled key-recovery procedure and test access to it during country-level disaster exercises.
