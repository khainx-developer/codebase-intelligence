# 0020 Bearer handler placement and caller context

Status: Accepted (M2)

## Context

Api references Mcp, so Mcp cannot reference Api. Workspace API keys are validated in `ApiKeyAuthenticationHandler` with claims `ci:kind`, `ci:workspace`, and `ClaimTypes.NameIdentifier` (key id). MCP tools must derive workspace scope from the credential, never from tool arguments.

## Decision

- Keep the **Bearer handler and claim constants** in `CodebaseIntelligence.Api/Auth`.
- Add **`ICallerContext`** / **`CallerIdentity`** in Application; Api implements **`HttpCallerContext`** via `IHttpContextAccessor`.
- MCP endpoint policy **`McpCaller`** requires a **workspace** key with workspace and key-id claims. **Admin keys** fail authorization and receive **404** (same non-disclosure pattern as REST workspace routes).
- MCP tool JSON uses **plain GUID strings** for ids; REST continues to serialize strongly typed ids as `{ "value": "…" }` where applicable.

## Consequences

- No project reference cycle; MCP stays a thin delegate layer.
- Tool handlers never accept `workspaceId` parameters.
- Clients must not send workspace id in MCP tool arguments; misuse is dropped from audit argument capture via allowlisting (see ADR 0021).