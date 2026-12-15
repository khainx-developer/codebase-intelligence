# 0019 MCP host topology

Status: Accepted (M2)

## Context

`CodebaseIntelligence.Mcp` started as a library referencing Application only. Architecture section 20 requires MCP without duplicating ingestion or query logic. We needed to choose a separate MCP process vs mounting on the API.

## Decision

- Mount MCP on the **existing Api host** at `/mcp`.
- `CodebaseIntelligence.Mcp` exposes **`AddCodebaseIntelligenceMcp`** and **`MapCodebaseIntelligenceMcp`** extension methods; Program.cs wires authentication and authorization before mapping.
- The Worker remains ingestion-only; it does not host MCP.

## Consequences

- One deployable surface for REST and MCP; shared Postgres, auth configuration, and health checks.
- MCP traffic uses the same TLS and operational footprint as the API.
- A dedicated MCP host remains possible later by reusing the Mcp project extensions in another ASP.NET Core entrypoint.