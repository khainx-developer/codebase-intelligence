---
name: add-connector
description: Add or modify a source connector (Git, Jira, GitHub, Documents). Use when implementing ingestion from an external system.
---

# Add a source connector

Connectors fetch and normalize. They own no knowledge-domain rules.

1. Create `CodebaseIntelligence.Connectors.<Source>` (use the `dotnet-module` skill). Reference only Domain/Application contracts.
2. Implement the connector contract from Application (`ISourceConnector`): validate connection, discover sources, initial sync, detect changes, fetch changed content, normalize, report status. Keep the contract identical across connectors.
3. Normalize into canonical source records (id, workspace, source, version/hash, content, source URL). Never return vendor DTOs across the boundary.
4. Persist a checkpoint per source (commit SHA, Jira `updated` timestamp, document hash). Advance the checkpoint only after the job's output is committed, so retries are safe.
5. Credentials come from options/secret store, never source control. Least-privilege scopes. Never log tokens.
6. Respect rate limits and pagination; use `HttpClientFactory` with resilience handlers (retry, timeout).
7. Honor exclusion rules (ignored files, size limits, binary files).
8. Tests: record/replay or fake the remote API; integration test for checkpoint resume and idempotent re-run.
