# 0006 AI interpretation approval

Status: Accepted (M3)

## Context

Module and repository summaries are stored as `Origin = AiInferred`, distinct from deterministic facts. Operators need control before agents treat generated text as trusted context.

## Decision

- New summaries are persisted with **`InterpretationStatus.Proposed`** by default.
- **`get_architecture`** and **`get_knowledge_context`** exclude `Proposed` (and `Rejected`) unless the caller passes **`includeProposed: true`**.
- **Acceptance** and **rejection** are **Application commands** (`IInterpretationReviewService`), workspace-scoped, with no UI in M3.
- Accepted interpretations are returned with explicit **AI-inferred** labelling (status and model) when included.

## Consequences

- Agents see only reviewed summaries by default; proposed text is opt-in.
- Review audit fields (`ReviewedAt`, `ReviewedBy`) are populated on accept/reject.
- Deterministic symbol and relationship tables are never modified by summary generation.