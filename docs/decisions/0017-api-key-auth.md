# 0017 API key workspace authentication

Status: Accepted (M1.5)

## Context

M1.2 exposed workspace and ingestion REST endpoints without authentication (ADR 0008 known gap). M1.5 adds a read API and must scope every request to a workspace before any data access.

## Decision

- Workspace API keys: 32 random bytes (CSPRNG), shown once as `ci_{prefix8}_{base64url43}` (55 characters). Store SHA-256 hash (32 bytes) and an 8-character `[a-z0-9]` prefix for lookup; verify with constant-time comparison. Never log secrets or hashes.
- Bootstrap admin key: configured as `Auth:AdminKeyHash` (64 hex chars, SHA-256 of the admin secret). Validated on start (`ValidateOnStart`). Only the Api host registers access control; the Worker does not need `Auth` configuration.
- Transport: `Authorization: Bearer <key>`. ASP.NET Core authentication handler produces claims `ci:kind` (`Admin` | `Workspace`) and `ci:workspace` (workspace keys only).
- Authorization: policy `Admin` for `POST /workspaces` and workspace API-key management; policy `Workspace` compares the route `workspaceId` to the claim and returns **404** with the same empty body as an unknown workspace (401 only for missing/invalid/revoked/expired keys). Admin keys never satisfy workspace routes.
- `POST /workspaces` remains the only path to create workspaces; workspace keys cannot create workspaces or manage keys.
- `ApiKey` rows are not filtered by `ICurrentWorkspace` (lookup precedes workspace resolution). After authorization, middleware sets `ICurrentWorkspace` from the workspace claim for EF filters.
- Revocation via `RevokedAt`; optional `ExpiresAt`. Closes ADR 0008 authentication gap; OIDC deferred to a later milestone.

## Consequences

- Existing API clients must send a valid key; provision admin and workspace keys before deploy.
- Plan item 0002 (API/MCP auth in v1) is satisfied for the REST API via this model; MCP in M2 reuses the same workspace scoping pattern.