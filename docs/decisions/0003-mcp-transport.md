# 0003 MCP transport

Status: Accepted (M2)

## Context

M2 exposes repository knowledge through MCP. Plan item 0003 asked which transports v1 must support (Streamable HTTP vs stdio).

## Decision

- **Streamable HTTP only** for M2, using the official C# MCP SDK `ModelContextProtocol.AspNetCore` with **`Stateless = true`** (no session affinity).
- MCP is mounted at **`/mcp`** on the existing API host behind workspace API key authorization.
- **stdio is deferred** until there is a concrete local-agent host requirement.

## Consequences

- Agents must speak Streamable HTTP and send `Authorization: Bearer` with a workspace key.
- Horizontal scaling of the API does not require sticky sessions for MCP.
- Local editor integrations that only support stdio need a separate bridge or a follow-up ADR.