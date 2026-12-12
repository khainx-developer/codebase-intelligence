---
name: add-mcp-tool
description: Expose a new platform capability as an MCP tool and REST endpoint. Use when adding or changing anything in CodebaseIntelligence.Mcp or the query API.
---

# Add an MCP tool

The capability lives in Application. MCP and REST are thin adapters over it.

1. Implement or extend the use case in `Application` (query handler/service) with typed request and result records. All logic, authorization, limits and ranking go here.
2. The result must include: matched entities, source references (repo, commit, path, lines), knowledge version, evidence type, confidence where relevant, and `Warnings`/`Truncated` fields.
3. Add the REST endpoint in `Api` mapping directly to the use case.
4. Add the MCP tool in `Mcp` using the official C# SDK attributes (`[McpServerToolType]`, `[McpServerTool]`, `[Description]`). The handler only: validates input, resolves the caller, calls the use case, maps the result.
5. Tool descriptions state when to use the tool and what scope it searches. Parameters: explicit `workspace`/`repository` scope, `limit` with a sane default and max, no unbounded depth (cap transitive depth).
6. Authorization is checked in the use case before retrieval. Denied or hidden items must not leak names or snippets.
7. Return focused results. No whole-file dumps; offer a follow-up tool or parameter for detail.
8. Tests: use-case unit tests, an API integration test, and an MCP test that calls the tool through the SDK client and asserts schema and workspace isolation.
9. Add the tool to the table in the architecture doc section 13 only if the design changed; update docs/plan.md.
