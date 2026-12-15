# 0005 Embedding provider and dimension

Status: Accepted (M3)

## Context

M3 adds semantic retrieval over code and Markdown chunks. CI and local development must not depend on external embedding APIs or model downloads.

## Decision

- Default **`IEmbeddingProvider`**: deterministic **feature hashing** over identifier tokens (camelCase split, punctuation, character trigrams). **Dimension 384**. No network and no model files.
- An **OpenAI-compatible HTTP** provider may be configured via options but is **disabled by default**.
- Vector storage uses PostgreSQL **pgvector** with `vector(384)` and cosine distance; see ADR 0022.
- Chunk text is passed through **`ISecretRedactor`** before embedding; secrets are never sent to a provider.

## Consequences

- Hybrid retrieval and evaluation tests run fully offline with stable vectors.
- Swapping to a remote model requires config only (same dimension must match ADR 0005).
- Wrong-dimension vectors are rejected at insert time.