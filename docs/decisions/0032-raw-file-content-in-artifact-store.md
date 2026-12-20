# 0032 Raw file content in the artifact store

Status: Accepted (knowledge indexing fix)

## Context

Knowledge indexing reads source and markdown text through `IArtifactStore`, keyed by SHA-256. The files table holds the git blob SHA-1 in `ContentHash`, which is used for change detection (ADR 0007, ADR 0008). Nothing wrote file content into the artifact store, so indexing of any git-ingested repository failed with "Artifact hash must be a 64-character hex SHA-256". The integration tests passed only because a test-only store read git blobs directly, which hid the production gap.

The architecture document places raw content in artifact storage ("raw and derived artifacts"), so the fix stores content there rather than reading git from the indexer.

## Decision

- **Ingestion stores content.** For each included file, `IngestionPipeline` reads the file from the commit checkout and calls `IArtifactStore.PutAsync`. The returned SHA-256 is recorded on the file row in a new nullable column `files.ArtifactSha256` (`varchar(64)`, migration `AddFileArtifactSha256`).
- **`ContentHash` keeps its meaning.** It stays the git blob SHA-1 and is still used for change detection. `ArtifactSha256` is the key for reading content.
- **Change detection includes the artifact hash.** A file whose blob is unchanged but whose `ArtifactSha256` is null is rewritten as a new version. This backfills rows written before this change when the same commit is ingested again.
- **Analysis runs for backfill.** `NeedsAnalysisAsync` returns true while any current file has no artifact hash, so a repeat ingest of an indexed commit does the write pass.
- **The indexer reads by `ArtifactSha256`.** A file with no stored content is skipped with a logged warning, and its symbols are indexed without lines.
- **Content comes from `git archive`.** The checkout is a `git archive` extraction, so content is the commit's exported tree. Files that `export-ignore` removes are not stored, and `export-subst` expands in the archive copy. Both are rare; the affected files get no artifact hash and are logged.

## Consequences

- Repositories ingested before this change have no content until the same commit (or a newer one) is ingested again. Indexing for them skips files until then.
- Each ingestion writes every included file to disk under `ArtifactStore:RootPath`. Storage grows with the repository size; deduplication is by content, so unchanged files are not stored twice.
- The ingestion pipeline opens one additional checkout per run for content, in addition to the analysis checkout.
- The test-only `GitBlobArtifactStore` shim is removed. Knowledge tests now run the real artifact store through the real ingestion path.
- Not in this decision: retention or garbage collection of artifacts that no current file references.
