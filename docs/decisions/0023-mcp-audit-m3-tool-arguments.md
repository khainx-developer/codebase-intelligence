# 0023 MCP audit allowlist for M3 tools

Status: Accepted (M3)

## Context

M3 adds MCP tools `get_architecture` and `get_knowledge_context` with new argument names. [ADR 0021](0021-mcp-audit-path-and-redaction.md) established the M2 allowlist and redaction rules; unlisted keys are omitted from persisted audit rows.

## Decision

Extend the audit argument allowlist (in `AuditArgumentRedactor`) with:

- `question` — natural-language query for `get_knowledge_context`
- `tokenBudget` — optional budget cap for context assembly
- `includeProposed` — optional flag to include `Proposed` AI interpretations

`question` values use the same **2048-byte cap** and **API-key-shaped redaction** (`ci_…` workspace keys) as other string arguments. Arbitrary prose in `question` is stored truncated but not otherwise redacted, so operators can debug retrieval without persisting secrets.

## Consequences

- M3 tool calls write useful audit rows without expanding the redaction surface beyond [ADR 0021](0021-mcp-audit-path-and-redaction.md).
- Future tools must add new argument names here (or a follow-on ADR) or those keys will be dropped from audits.