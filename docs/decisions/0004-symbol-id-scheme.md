# 0004 Symbol ID scheme and knowledge versioning

Status: Partially superseded by 0007

## Context
Ingestion must be idempotent and knowledge must be version-aware (architecture doc sections 7.4, 9.2, 12.2).

## Decision
- Every file, symbol and relationship has a deterministic GUID: SHA-256 of a kind prefix plus its natural key, truncated to 16 bytes (`DeterministicId`).
  - File: repository id + normalized path (forward slashes, no leading slash).
  - Symbol: repository id + symbol key. For C# the key is the Roslyn documentation-comment ID; other analyzers define an equivalent stable key.
  - Relationship: source kind/id + type + target kind/id or external key.
- Re-running ingestion therefore upserts the same rows. Workspace, repository, knowledge version and job IDs are random (UUIDv7).
- One row per entity holds the current state. `ValidFromVersion` / `ValidToVersion` (repository-scoped `KnowledgeVersion.Number`) give the range in which the entity existed; null `ValidToVersion` means current. Re-appearance clears `ValidToVersion`. Per-commit history is not duplicated: evidence carries the commit SHA and Git holds the rest.
- Relationship targets are either a known entity (`TargetKind` + `TargetId`) or an unresolved/external reference (`TargetExternalKey`). A check constraint requires exactly one.

## Consequences
- Renaming or moving a symbol changes its key, so it appears as remove plus add. Rename tracking is a later enrichment.
- Parent/child and workspace consistency is enforced by the application, not composite foreign keys.
- Full-text search tokenizes identifiers by punctuation and camelCase in SQL (`SearchText.Tokens`), so changing it requires a migration.
