# 0025 Markdown document connector

Status: Accepted (M4 slice 2)

## Context

M4 slice 2 adds a connector that ingests Markdown files from a local directory into `documents` and `sections`. Files carry no commit, so this ADR records how versions, inactive documents, section replacement, IDs and hashes work.

## Decision

- **Version:** an integer that starts at 1 and rises by 1 when the content hash changes. An unchanged re-run keeps it.
- **Absent files:** a file that is no longer found is marked inactive (`IsActive = false`). Document and Section rows are never deleted for this. A file that reappears becomes active again and follows the version rule above.
- **Exception to "never delete Document or Section rows":** when a document's content hash changes, its Section rows are deleted and re-inserted in the same run's transaction, because ordinal-based `SectionId`s shift. Document rows are never deleted. Sections of unchanged or inactive documents are never touched. The user confirmed this.
- **Configuration:** `Documents:RepositoryRoot` is an absolute local directory. `Paths` are relative to it. `SourcePath` is stored relative to the root with forward slashes. `RepositoryId` is required.
- **Section tree:** ATX headings of levels 1-6 define nesting. A level-0 root section holds the text before the first heading. Setext headings are plain text. Fenced code (```` ``` ```` and `~~~`) is body text, so `#` lines inside it are not headings.
- **IDs:** `DocumentId` comes from the workspace, the repository and the normalized path. `SectionId` comes from the `DocumentId` and the zero-based ordinal.
- **Hash:** the file is decoded as strict UTF-8, the BOM is stripped, line endings are normalized to LF, then SHA-256 is taken and written as lowercase hex.
- **Provenance:** `Origin.SourceSystem` marks these facts. As in ADR 0024, non-Git connectors do not use `knowledge_versions` or `ingestion_jobs`.
- **Limits and defaults:** `MaxFileBytes` 1 MiB, `MaxFilesPerRun` 5000, `MaxTotalBytes` 64 MiB. A run over `MaxFilesPerRun` or `MaxTotalBytes` fails and never truncates. Oversize and invalid-UTF-8 files are seen but not snapshotted.

## Empty-root guard (AC19, AC20)

- **Where:** the store evaluates the guard inside the run's single transaction, before any write. The ingestion service always calls the store once, even with empty input, so the store decides the outcome.
- **Fails:** a run that finds no `.md` file, or whose `RepositoryRoot` does not exist at run time, fails with `DocumentIngestionException` when the repository has active documents. Nothing is changed: the transaction rolls back and every `IsActive` flag stays as it was.
- **Succeeds:** the same run succeeds with no rows written when the repository has no active documents. Existing inactive rows stay as they are.
- **"Found" (Q1):** at least one file was read successfully. Files skipped for size, invalid UTF-8 or the count limit do not count. Skipped files are still reported as seen, so a non-empty run never deactivates them.
- **Scanner and startup:** at run time a missing root or path yields no files and does not throw. Startup validation still requires the root to exist when `Enabled` is true.
- **Scope:** a run that finds only some files still marks the missing ones inactive (AC17).
- **Exception type:** `DocumentIngestionException` lives in Application so Infrastructure does not reference the connector.

## Consequences

- Section rows are the one place where rows are replaced. Anything that references a `SectionId` must tolerate it changing when the document content changes.
- Inactive documents keep their history and their sections, so they stay available as evidence.
- A wrong or missing root cannot deactivate a repository's documents: the run fails and changes nothing. The fix is to correct the root and re-run.
