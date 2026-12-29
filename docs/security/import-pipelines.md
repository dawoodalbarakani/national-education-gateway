# Institution Data Import Pipelines

## Scope and processing model

NEG v1 accepts JSON import batches through an institution-scoped API. A batch is validated and staged first; processing then writes validated rows into the tenant-owned `ImportedRecords` staging sink. This generic sink is not a replacement for SIS, LMS, ERP, or other domain systems. Domain modules can consume the staged records through controlled adapters in later work. The current release does not accept arbitrary file uploads or run background workers; processing and retries are explicit API operations.

## Supported schema contracts

Schema version `1.0` supports four domains:

- `institution.reference`: external reference, code, name, status; classification Public or Internal.
- `academic.term`: external reference, code, name, ISO start/end dates, status; classification Public or Internal.
- `course.catalog`: external reference, code, name, credit hours (1–60), status; classification Public or Internal.
- `learner.enrollment`: external reference, pseudonymous learner reference, term code, course code, status; classification Confidential or Restricted. The learner reference must use the `PSEUDO-` prefix. Direct names, national identifiers, contact details, and other unapproved fields are not accepted.

All domains use strict property allow-lists, reject unknown or duplicate JSON properties, require the row key to match `externalReference`, and reject credential-like property names, embedded credential literals, and URL userinfo. Status values are `active`, `inactive`, or `archived`.

## Limits

- Maximum 5,000 rows per batch.
- Maximum 64 KiB per row payload.
- Maximum 16 MiB total serialized payload per batch.
- Maximum 3 processing attempts per row.
- Schema version `1.0` only in this release.

## Idempotency and deduplication

A batch idempotency key is unique within the institution, source system, and data domain. The request fingerprint includes source system, domain, schema version, classification, mode, record keys, and payload hashes. Repeating the same request returns the existing batch; reusing the key with different content returns HTTP 409.

Record keys are unique within a batch. A repeated key in one batch is rejected. Across batches, the staging sink deduplicates on institution + data domain + record key:
- Same payload hash: mark the row `Duplicate` without writing a second copy.
- Different payload with `CreateOnly`: mark `Conflict` and preserve the existing staged record.
- Different payload with `Upsert`: update the staged record and mark `Updated`; the stored classification is monotonic and never downgraded by a lower-classification batch.

## Batch and record states

Batch states: `Ready`, `PartiallyRejected`, `Processing`, `Completed`, `Failed`, `Rejected`.

Record states: `Validated`, `Rejected`, `Processing`, `Imported`, `Duplicate`, `Updated`, `Conflict`, `Failed`.

Validation occurs at batch creation. Invalid rows remain visible with structured error codes; valid rows can still proceed in a partially rejected batch. Processing attempts are append-only and include outcome, error code, bounded message, timestamp, and correlation ID. Transient persistence failures mark eligible rows Failed; operators can call the retry endpoint. Retries are capped at three attempts. Conflicts and validation rejections are not silently retried.

## Authorization and isolation

All routes require an authenticated active institution member. The member's clearance level must meet or exceed the batch classification for creation, processing, record inspection, and attempt-history access. Batch listings are filtered to the caller's clearance. Upserts preserve the highest classification already assigned to a staged record. Permissions:
- `imports:manage:any`: create, process, and retry batches.
- `imports:read:any`: list and inspect batches, records, and attempts.

Import batches, records, staged records, and attempts are tenant-scoped by the institution. PostgreSQL RLS and the persistence write guard enforce this boundary. Runtime deletion is not permitted; import history and attempt records remain immutable.

## API

- GET `/api/v1/institutions/{institutionId}/imports/contracts`
- POST `/api/v1/institutions/{institutionId}/imports`
- GET `/api/v1/institutions/{institutionId}/imports`
- GET `/api/v1/institutions/{institutionId}/imports/{batchId}`
- POST `/api/v1/institutions/{institutionId}/imports/{batchId}/process`
- POST `/api/v1/institutions/{institutionId}/imports/{batchId}/retry`
- GET `/api/v1/institutions/{institutionId}/imports/{batchId}/attempts`

