# 0031 Candidate links and source-comment links

Status: Accepted (M4 slice 3b)

## Context

M4 slice 3b adds two things to the linking work of slice 3a: candidate links, which are proposals with a confidence and a review status, and links from Jira keys written in source comments. Symbol-name matching is not part of this slice. The user decided that candidate confidence and review status are nullable columns on the relationship table, and that canonical-model changes are recorded here.

The existing `Origin` values do not fit a candidate. `SourceLink` states a fact the source wrote down. `AiInferred` means model output with a prompt, model and approval. `Deterministic` and `SourceSystem` are facts. A candidate is a heuristic proposal that is neither a fact nor model output, so it needs its own value.

## Decision

- **Origin.Candidate** (new, the only new `Origin` value): a heuristic proposal that two things may be related. It is never presented as a fact. It is stored as text like every enum, so the value needs no data migration.
- **RelationshipType.RelatesToFile** (new): an issue to a current file of the repository. The source is the issue (`EntityKind.Issue`), so the edge runs outward from the issue as the other Jira edges do.
- **Review columns** on `relationships`, both nullable and added by migration `AddRelationshipCandidateLinks`:
  - `CandidateConfidence` (`Confidence`). It is the same value as `Confidence` on a candidate row.
  - `CandidateStatus` (new enum `LinkReviewStatus`: `Proposed`, `Accepted`, `Rejected`). Slice 3b only writes `Proposed`; nothing changes it yet.
- **Check constraint** `ck_relationships_candidate`: an `Origin = 'Candidate'` row must carry `LinkEvidence`, a confidence that is not `High`, and a review status. The database refuses anything else, and the existing `ck_relationships_link_evidence` is unchanged. Existing rows have no candidate origin, so they stay valid.
- **Candidate signal (only one in 3b):** an issue key and a current file path named in the same document section, at the same section level. Confidence is `Low`. `CandidateLinkRules` refuses `High` and any status other than `Proposed`. The issue must already be ingested and the file must resolve to a current file, so no candidate points at nothing.
- **Candidate identity:** `RelationshipId.ForLink(workspace, Issue, issueId, null, RelatesToFile, normalizedPath)`. The first row for a pair keeps its evidence; a later run or document version that names the pair again inserts nothing and rewrites nothing.
- **Stated links are unchanged.** A key and a path that a section states still produce `Origin.SourceLink` rows exactly as in slice 3a. A candidate is an additional row, never a replacement.
- **Source-comment links:** the scanner reads the current source chunks of the repository (`ValidToVersion` null, languages `CSharp`, `TypeScript`, `JavaScript`) and finds `//` and `/* */` comments, skipping string and template literals. A Jira key in a comment is an explicit mention, so it is `Origin.SourceLink` with `explicit-link/v1`, and each key keeps the line it is on. The scanner is lexical, so the Roslyn analyzer and the TypeScript analyzer are unchanged and no analyzer kind is added.
- **Source of a comment link:** `EntityKind.File` with `LinkSourceIds.ForSourceFile(repository, path, commitSha)`, a deterministic id for the file as it was at that commit. It is not a `FileId`, because `FileId` is per version span (ADR 0007) and would make the link go stale on every edit.
- **Closing exemption:** `IngestionStore` no longer closes `Origin.Candidate` rows during a code re-index, the same exemption `SourceLink` already has (ADR 0026).

## Consequences

- Candidate rows are not closed when the section that produced them changes. They stay `Proposed` until a later slice reviews them. Slice 3b has no way to retire one.
- A candidate's evidence is the first document version that named the pair. Later versions do not rewrite it.
- A reader of comment links must join on `LinkEvidence.CommitSha` or the marker, not on `File.Id`, because the source id is commit-scoped.
- Source-comment links have no production caller yet: `LinkSourceCommentsAsync` is exercised by tests only, as `LinkGitAsync` is. Candidate links are produced by the document ingestion path that already exists.
- Concurrent candidate writes for one repository are serialised by a transaction-scoped advisory lock, so a second run waits and then finds the rows the first run wrote.
- The comment scanner is lexical. It does not recognise JavaScript regex literals, and a chunk that starts inside a block comment or string can hide a key. A chunk-start miss loses a link. A regex containing `//` can make the rest of its line look like a comment, so a Jira key written there would be linked wrongly. Both are rare and both are accepted for slice 3b.
- `LinkSourceCommentsAsync` loads every current source chunk of the repository into memory. It must be batched before a production caller uses it.
- Not in this slice: symbol-name matching, AI-assisted candidate analysis, MCP tools for linking, and any change to the Application query services.
