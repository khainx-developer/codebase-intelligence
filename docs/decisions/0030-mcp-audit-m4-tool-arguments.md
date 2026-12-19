# 0030 MCP audit allowlist for M4 tools

Status: Accepted (M4)

## Context

M4 adds MCP tools `search_requirements`, `get_issue_context`, `get_related_issues`, `search_documentation` and `get_document_section`. [ADR 0023](0023-mcp-audit-m3-tool-arguments.md) requires new argument names to be allowlisted or they are dropped from audit rows.

## Decision

Extend the `AuditArgumentRedactor` allowlist with `issueKey`, `projectKey`, `status`, `includeComments`, `documentId`, `sectionId` and `headingPath`. `query`, `limit`, `cursor` and `repositoryId` are already allowed. The same 2048-byte cap and API-key-shaped redaction apply.

## Consequences

- Audit rows show which issue or document a call targeted, without persisting comment or document text (tool results are never audited).
