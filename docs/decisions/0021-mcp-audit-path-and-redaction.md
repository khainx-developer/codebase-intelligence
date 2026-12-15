# 0021 MCP audit path and argument redaction

Status: Accepted (M2)

## Context

Architecture requires audit records for knowledge access. M2 adds MCP tools that must not persist Bearer secrets or unbounded argument payloads.

## Decision

- Application port **`IAuditLog`** with synchronous **`WriteAsync`**; Infrastructure persists **`tool_call_audit`** (workspace-scoped, EF migration).
- Each MCP tool call (including errors and invalid arguments) writes one row: key id, workspace id, tool name, outcome (`Ok|NotFound|Invalid|Error`), redacted arguments JSON, duration ms, UTC timestamp from **`TimeProvider`**.
- **Argument allowlist:** `query`, `limit`, `cursor`, `repositoryId`, `kind`, `language`, `symbolId`, `depth`. Other keys are omitted. M3 additions are in [ADR 0023](0023-mcp-audit-m3-tool-arguments.md).
- Replace values matching workspace key pattern `ci_[a-z0-9]{8}_[A-Za-z0-9_-]{43}` with **`[REDACTED]`** before storage.
- **Cap** stored JSON at **2048** bytes; append **`...[truncated]`** after redaction so truncation cannot expose partial secrets.
- **Fail-open:** if audit write fails, log tool name and exception type only (no arguments, no secrets) and return the tool result unchanged.
- SDK binding failures (e.g. non-integer `limit`) record outcome **`Invalid`** when the tool pipeline returns `isError` without a recorder outcome.
- No retention policy or audit query API in M2.

## Consequences

- Operators can investigate MCP usage per workspace from Postgres.
- Audit failure does not block knowledge retrieval.
- Manual validation should confirm 401 responses omit `WWW-Authenticate` if clients rely on that behaviour.