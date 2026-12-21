# 0034 Symbol-name candidate links

Status: Accepted (M4 slice 3c)

## Context

ADR 0031 left symbol-name matching out of slice 3b. Its only candidate signal is an issue key and a file path that one document section names together. A section that names a Jira key and a class by name (for example "PAY-9 changes OrderService") is a likely link to the file that declares that class, but no candidate is made today.

The user approved option 1 in the discussion: reuse the existing relationship types and add no canonical-model change. The original wording of that option said the candidate would point at the symbol. The model has no relationship type from an issue to a symbol, and adding one is a canonical-model change, so the candidate points at the file that declares the symbol instead.

## Decision

- **Signal:** a Jira key and a type name in the same document section, at the same section level. The name must be declared by exactly one current type symbol in the repository. The candidate is for the file that declares the type.
- **Type names only:** class, interface, struct, enum and record. Methods and functions are left out; their names are too common to point at one file.
- **Name shape:** PascalCase, at least five characters, matched as a whole identifier (`SharedHelper`, not `myOrderService`). Lower-case words and Jira-like tokens are never names. This is lexical and cheap, and it keeps common words such as `Orders` and `Table` from becoming signals on their own.
- **Ambiguity:** a name declared in more than one file is skipped. A candidate to the wrong file would be worse than none.
- **Current file only:** the declaring file must be current (`ValidToVersion` null), as for file-path candidates, so no candidate points at nothing.
- **Storage:** existing `RelatesToFile` rows with `Origin.Candidate`, confidence `Low`, status `Proposed`, and `candidate-link/v1`. Evidence is the section and the line of the name mention, with the Jira key set. No new enum value, no migration, no change to the canonical model.
- **Identity and re-runs:** the candidate row id is the existing `RelationshipId.ForLink` for the issue and file pair. A re-run inserts nothing and rewrites nothing, as before.
- **Stated links are unchanged.** A file path a section states still produces `Origin.SourceLink` rows. A symbol-name candidate never replaces them.

## Consequences

- A candidate names the file, not the symbol. A reader who wants the symbol can look it up in that file. The file-level target is the honest limit of the existing types; a symbol-level target would need a new relationship type, which needs its own decision.
- The candidate does not record which name matched. Its evidence has the line of the mention, so the name can be read from the source. If review needs the name stored, that is a later slice.
- Matching is exact and case-sensitive. A type renamed in source gets no new candidate, but its existing candidate row is not closed by re-indexing (ADR 0031), so the row stays `Proposed` until a review retires it. Slice 3c adds no retirement path, as slice 3b has none.
- The signal is weak. Confidence stays `Low` and status stays `Proposed`; no reader may present it as a fact.
- Not in this slice: method and function names, symbol-level targets, MCP tools for reviewing candidates, and any change to Application query services.
