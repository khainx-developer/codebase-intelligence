# 0022 M3 retrieval storage and ranking

Status: Accepted (M3)

## Context

M3 adds retrieval-side tables, hybrid ranking, and evaluation thresholds without new message brokers or search engines.

## Decision

- **No new NuGet packages** for pgvector: `vector(384)` columns and HNSW indexes are created via EF migrations; reads/writes use **raw SQL** with `CAST(@v AS vector)` through Npgsql.
- **Exception (approved by the project owner):** `Microsoft.EntityFrameworkCore.Design` is added to `CodebaseIntelligence.Api` as a design-time-only package (`PrivateAssets=all`) so `dotnet ef migrations` can run. It is not a runtime dependency.
- **Three new tables only**: `source_chunks`, `chunk_embeddings`, `ai_interpretations`. Canonical `symbols`, `relationships`, and `files` are unchanged.
- **Hybrid fusion**: Reciprocal Rank Fusion with **k = 60** over exact, FTS, vector, and graph lists. Weights: exact identifier list **2.0**, other lists **1.0**.
- **Limits**: default **20** results, max **50**; graph expansion default depth **1**, max **2**; default token budget **2000**, max **8000** (estimate **characters / 4**).
- **Indexing trigger**: after a knowledge version is published, the Worker runs **`KnowledgeIndexer`** per repository whose chunks have `LastSeenVersion` behind the published number (DB probe).
- **Evaluation**: `tests/CodebaseIntelligence.EvaluationTests/Dataset/questions.v1.json` must keep **recall@10 ≥ 0.6** for the M3 baseline or CI fails.

## Consequences

- Migrations are additive; rollback drops the three tables and optionally the `vector` extension manually.
- Vector queries set session-local HNSW scan parameters in a transaction.
- Mean context size and mean retrieval latency are recorded in evaluation test output.