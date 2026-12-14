# 0018 Query API paging, FTS, and dependency depth

Status: Accepted (M1.5)

## Context

M1.5 adds authenticated read endpoints over published knowledge: exact and full-text search, symbol detail, files, and outgoing dependencies.

## Decision

- **Visibility** (supersedes the last bullet of ADR 0007 for readers): a row is readable when `ValidFromVersion <= P` and (`ValidToVersion` IS NULL OR `ValidToVersion > P`), where `P` is the repository's current `Published` `knowledge_versions.Number`. `Building`/`Failed` spans are never returned.
- **Paging**: opaque keyset cursor (base64url JSON: last sort key plus query fingerprint; FTS rank stored as IEEE float bits). Default `limit` 50, maximum 200; `limit < 1` → 400; `limit > 200` clamped with a warning (not `truncated`).
- **FTS**: PostgreSQL `simple` config with the existing camelCase/punctuation tokenization (`SearchText.Tokens`). Symbol `SearchVector` weights: Name **A**, QualifiedName **B**, Signature **C**. Client query tokens are lowercased `[a-z0-9]+`, ANDed in `to_tsquery`, last token prefix `:*`. Whitespace- or punctuation-only queries → 400.
- **Dependencies**: outgoing edges only; default depth 1, maximum depth 3 (larger → 400). BFS with visited node and edge sets; cycle-safe. Cap **500** edges per response; when hit, `truncated: true` and a warning (repeated on continuation pages). Each edge includes depth, type, target symbol or external key, origin, confidence, evidence.
- **Ingestion wiring** (exit scenario): after file upsert, checkout commit under `Git:WorkRoot`, run keyed `ICodeAnalyzer` per detected language, persist symbols and relationships inside the publish transaction (idempotent upsert/close spans), `IngestionPhase.Analyzing`. Re-index when files exist but no current symbols (`NeedsAnalysisAsync`).

## Consequences

- New EF migration alters symbol `SearchVector` and adds `api_keys`.
- Worker requires `Git:WorkRoot` and analyzer registration; TypeScript analysis needs Node 22+ in test/CI.