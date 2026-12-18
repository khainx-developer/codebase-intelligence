# 0027 Link evidence record

Status: Accepted (M4 slice 3a)

## Context

`SourceEvidence` is commit-scoped: it holds a file id, a commit sha and a line range. A link can come from a document version, a branch or a pull request, none of which fits it. The user decided that `SourceEvidence` stays unchanged and links get their own evidence record.

## Decision

- **Record:** `LinkEvidence` in Domain has `Repository`, `SourceKind`, `Reference` (commit sha, branch name, pull request reference such as `#12`, or document source path), `DocumentVersion?`, `CommitSha?`, `StartLine`, `EndLine` and `JiraKey?`. Lines are 1-based and inclusive, counted in the source text: the commit message, the pull request title (line 1) followed by its body, the branch name (line 1), or the normalized document text. A mention's evidence range is the line the key or path is on.
- **Validation:** `LinkEvidence.Validate()` throws `ArgumentException` for an empty repository, an empty reference, a start line below 1 or an end line before the start. The store validates every record before it writes anything, so one bad record stores nothing.
- **Storage:** a nullable `jsonb` column `relationships."LinkEvidence"`, mapped as an EF Core JSON complex property (`ComplexProperty(x => x.LinkEvidence, c => c.ToJson())`). It is added by the additive migration `AddRelationshipLinkEvidence`. The enum inside it is stored as text like every other enum.
- **Check constraint:** `ck_relationships_link_evidence`: `"Origin" <> 'SourceLink' OR "LinkEvidence" IS NOT NULL`. A `SourceLink` row cannot exist without link evidence even if a writer skips the store.
- **Required `SourceEvidence`:** `Relationship.Evidence` stays required and unchanged. Link rows fill it with a short marker in the 64-character `CommitSha` column, as `JiraEvidence.Marker` does for Jira rows: `link:<kind>:<sha or @vN>`. A source with neither a sha nor a version (a branch or pull request) uses its reference instead. The marker is cut to 64 characters at a fixed position and never throws. The file id is null and the lines repeat the evidence range. The marker is a label for existing readers; `LinkEvidence` is the authority.

## Consequences

- No existing reader or column contract changes. The only schema change is one nullable column and one check constraint.
- Readers of link rows should use `LinkEvidence`, not the marker.
- A raw SQL insert that sets `Origin = 'SourceLink'` without `LinkEvidence` is rejected by the database.
