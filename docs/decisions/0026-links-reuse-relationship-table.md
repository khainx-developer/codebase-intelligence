# 0026 Explicit links reuse the relationship table

Status: Accepted (M4 slice 3a)

## Context

M4 slice 3a stores links that a source states outright: a Jira key in a commit message, branch name, pull request or Markdown document, and a code file path in a Markdown document. The user decided to reuse the `relationships` table rather than add a link table, and to use the existing `Origin.SourceLink`. Candidate links, source-comment links and symbol-name matching are slice 3b.

## Decision

- **Table:** link rows live in `relationships`. No new table and no new `Origin` value. Every link row has `Origin.SourceLink`; the slice never writes `AiInferred`. The store forces `Origin`, `Confidence.High`, `ExtractionMethod = "explicit-link/v1"`, `AnalyzerVersion = "linker/1"` and `ValidFromVersion = 0`, so callers cannot choose them.
- **Types:** new `RelationshipType` values `MentionsIssue` and `MentionsFile`.
- **Entity kinds:** new `EntityKind` values `Commit`, `Branch`, `PullRequest`, `Document` and `Section`. `Relationship.SourceKind` cannot name a document, section or git source otherwise, and the alternative (labelling them `Repository`) would misstate the source. Enums are stored as text (max length 32), so neither enum change needs a migration. This goes beyond the requirement's wording ("no canonical-model change beyond new `RelationshipType` values"); the user approved it.
- **Sources without a row:** commits, branches and pull requests have no entity row. Their ids are deterministic: `LinkSourceIds.ForCommit(repo, sha)`, `ForBranch(repo, name)` (a leading `refs/heads/` is removed) and `ForPullRequest(repo, number)`. Documents and sections use `DocumentId` and `SectionId`.
- **Link id:** `RelationshipId.ForLink(workspace, sourceKind, sourceId, sourceVersion, type, targetKey)`. `sourceVersion` is the document version for Document and Section sources and empty for git sources (the sha is already in `sourceId`). `targetKey` is the Jira key or the normalized path. The id never depends on whether the target is resolved.
  - A re-run on identical input produces identical ids, so it inserts nothing.
  - Workspace is part of the hash, so identical input in two workspaces gives separate rows.
  - A new document version gives new ids, so the rows of earlier versions are never rewritten.
- **Unresolved Jira targets:** a key whose project prefix is a known workspace project is always stored. If the issue is not ingested yet, the row keeps `TargetExternalKey = key` and no target id. When the issue exists on a later run, the same row gets `TargetKind = Issue`, `TargetId = IssueId.For(workspace, key)` and a null external key, in place. This is the only rewrite of an existing row. Keys with an unknown prefix (for example `UTF-8`, `SHA-256`) are not stored; they are counted and reported as warnings.
- **File targets:** a path becomes a `MentionsFile` row only when it equals, ordinally, the path of a current file (`ValidToVersion` null) in the document's own repository and workspace. Other paths are counted as unresolved and not stored. `FileId` is per version span (ADR 0007), so a stored file target can go stale; the next linker run refreshes it with the same in-place update.
- **No reading side yet:** the existing symbol readers filter `SourceKind == Symbol`, so link rows do not reach them.

## Closing exemption

`IngestionStore` closes every open relationship of a repository that a code extraction did not produce. Link rows carry `RepositoryId`, so they would be closed by the next code re-index. The close now excludes `Origin.SourceLink`. Any future non-code relationship that carries `RepositoryId` needs the same exemption.

## Consequences

- Link rows of older document versions keep `ValidToVersion == null`. A slice 4 reader must choose rows by `LinkEvidence.DocumentVersion` against the document's current version instead of relying on `ValidToVersion`.
- Concurrent linker runs on the same input can both insert, and one then fails on the primary key. There is no retry code; a retry is idempotent.
- No caller supplies `GitLinkInput` yet, because nothing in `src` reads commits, branches or pull requests (M5). `LinkGitAsync` is exercised by tests only.
- Evidence for these rows is described in [ADR 0027](0027-link-evidence-record.md).
