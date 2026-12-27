# 0033 Embedding model for semantic retrieval

Status: Proposed

## Context

ADR 0005 chose a deterministic feature-hashing embedding provider (384 dimensions) as the default, so CI and local runs need no network or model files. An OpenAI-compatible HTTP provider exists in `CodebaseIntelligence.Knowledge` but is disabled by default.

The hashing provider matches identifier tokens, camelCase parts and character trigrams. It does not capture meaning, so a natural-language question with no matching identifier (for example, "where do we retry failed uploads?") may miss relevant code. The evaluation set (ADR 0022, recall@10 floor 0.6) measures this, but the current results are not recorded in this ADR.

Choosing a real model adds an external dependency (a model server or API) and a data-egress path for code chunks, so it needs an explicit decision.

## Options

1. **Keep hashing as the default; no change.** No new dependency and no egress. Semantic recall stays limited to identifier-like queries.
2. **Run a local OpenAI-compatible embedding server (self-hosted model) at 384 dimensions.** Keeps code on the machine. Needs a model choice that outputs 384 dimensions, or a dimension change, which would be a migration and a new ADR.
3. **Use a hosted embedding API.** Best quality per setup effort. Sends redacted code chunks to a third party, so it needs an explicit approval for code egress and a retention review.

## Decision

Option 2: a self-hosted, 384-dimension model served locally. The model is `BAAI/bge-small-en-v1.5` (384 dimensions, 512-token limit), served by Hugging Face text-embeddings-inference (TEI) in docker compose.

- **New infrastructure dependency (approved by the decision owner):** the `tei` service in `docker-compose.yml`, image `ghcr.io/huggingface/text-embeddings-inference:cpu-1.10` (x86_64; `cpu-arm64-1.10` on aarch64). It is opt-in (`docker compose --profile tei up -d tei`). Compose sets `--max-client-batch-size 64` and `--max-batch-tokens 32768` because the server defaults (32 and 16384) are below a batch of 64 chunks of 512 tokens.
- **Hashing stays the default** everywhere (`Embedding:Provider` is `hashing`), including tests and CI. bge is selected by configuration (`Embedding:Provider=tei`, `Embedding:Tei:BaseUrl`, `Embedding:Tei:Model`). No code leaves the machine; chunks sent to TEI have already passed `ISecretRedactor`.
- **Provider:** `TeiEmbeddingProvider` calls TEI's `/embed` route with `truncate: true`. The bge query instruction `Represent this sentence for searching relevant passages: ` is added client-side to questions only (`IEmbeddingProvider.EmbedQueryAsync`), never to indexed chunks.
- **512-token limit:** with the TEI provider the effective chunk size is 1,500 characters (hashing keeps 8,000), each input is capped at `Embedding:Tei:MaxInputChars` (2,000) with a logged warning, and the server also truncates. Existing repositories keep their stored larger chunks until a new knowledge version is indexed.
- **Re-embedding:** embedding is batched (`Embedding:Tei:BatchSize`, 64), each batch in its own transaction. A Worker job (`EmbeddingBackfillWorker`) embeds chunks with no vector or a vector stored under another `Model`, with no new commit or knowledge version, and resumes safely after interruption. `chunk_embeddings` is keyed on `ChunkId`, so a model change overwrites in place; there is no schema change.
- **Server down:** the provider throws `EmbeddingUnavailableException`; search returns exact and full-text results with the existing warning `Retrieval degraded: vector search unavailable; using exact and full-text only.` (API and MCP), and indexing completes without vectors for the backfill to fill later.
- **`MinVectorSimilarity`:** the similarity floor is now per provider (`IEmbeddingProvider.MinSimilarity`). Hashing keeps 0.15. For bge it is `Embedding:Tei:MinVectorSimilarity`, currently a provisional 0.5. The sweep over the evaluation set (ADR 0022) is `EmbeddingSweepTests` (set `EVAL_TEI_URL`); the table and the chosen value below must be filled in from a run against TEI before this value is treated as tuned. The chosen value must keep recall@10 at or above the 0.6 floor.

### MinVectorSimilarity sweep

Not yet run: the sweep needs a running TEI server. Record the table from `EmbeddingSweepTests`, the chosen value and the reason here.

Option 3 (hosted API) and any dimension change remain out of scope; a dimension change needs a new ADR and migration per ADR 0005.

## Consequences

- TEI is an optional local dependency; CI and tests never start it.
- The before and after numbers are kept outside the repository. When delivered, this ADR will record only the sweep values and the chosen `MinVectorSimilarity`.
- Any remote provider must receive only chunks that passed `ISecretRedactor`, as ADR 0005 already requires.
