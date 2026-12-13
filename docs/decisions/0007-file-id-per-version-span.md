# 0007 File id per version span

Status: Accepted (M1.2)

## Context

M1.1 stored one `files` row per `(RepositoryId, Path)` with `FileId` derived from repository and path only (ADR 0004). Delete and re-add at a later commit, and close-then-insert updates, need multiple rows per path and stable ids per version span.

## Decision

- `FileId` is deterministic from repository id, normalized path, and `ValidFromVersion` (`DeterministicId` prefix `file`).
- `files.Id` is that `FileId`; there is no separate `FileId` column.
- One row is one version span: open span has `ValidToVersion = null`.
- Partial unique index `UX_files_RepositoryId_Path_current` on `(RepositoryId, Path) WHERE "ValidToVersion" IS NULL`.
- Non-unique history index `IX_files_RepositoryId_Path_history` on `(RepositoryId, Path)`.
- Path identity across spans is `(RepositoryId, Path)`, not `FileId`.
- `Symbol.FileId` and evidence `FileId` reference the `files.Id` span in force at extraction time.
- Upsert closes changed current rows (`ValidToVersion = n`) before inserting new current rows in the same transaction.
- Failed-run cleanup: for each stale `Building`/`Failed` version `n` (highest first), delete rows with `ValidFromVersion = n`, then reopen rows with `ValidToVersion = n`, then mark version `Failed`.
- M1.5+ readers must only use file rows whose `ValidFromVersion` belongs to a `Published` knowledge version.

## Consequences

- Supersedes the file-id and one-row-per-entity parts of ADR 0004 for files. Symbols and relationships keep ADR 0004.
- M1.1 test rows used path-only ids; no migration rewrites them.