# 0033 Embedding model for semantic retrieval

Status: Proposed (decision needed; not accepted)

## Context

ADR 0005 chose a deterministic feature-hashing embedding provider (384 dimensions) as the default, so CI and local runs need no network or model files. An OpenAI-compatible HTTP provider exists in `CodebaseIntelligence.Knowledge` but is disabled by default.

The hashing provider matches identifier tokens, camelCase parts and character trigrams. It does not capture meaning, so a natural-language question with no matching identifier (for example, "where do we retry failed uploads?") may miss relevant code. The evaluation set (ADR 0022, recall@10 floor 0.6) measures this, but the current results are not recorded in this ADR.

Choosing a real model adds an external dependency (a model server or API) and a data-egress path for code chunks, so it needs an explicit decision.

## Options

1. **Keep hashing as the default; no change.** No new dependency and no egress. Semantic recall stays limited to identifier-like queries.
2. **Run a local OpenAI-compatible embedding server (self-hosted model) at 384 dimensions.** Keeps code on the machine. Needs a model choice that outputs 384 dimensions, or a dimension change, which would be a migration and a new ADR.
3. **Use a hosted embedding API.** Best quality per setup effort. Sends redacted code chunks to a third party, so it needs an explicit approval for code egress and a retention review.

## Recommendation (for the decision maker)

Keep option 1 as the default. Run the evaluation set once with option 2 on a 384-dimension model, in a separate branch or local config, and compare recall@10 with the hashing baseline. Choose option 3 only if the owner approves code egress. Accepting any option that changes the dimension requires a new ADR and migration per ADR 0005.

## Decision needed

- Which option to adopt, or whether to defer until after the M2 validation (see [m2-mcp-validation.md](../m2-mcp-validation.md)) shows whether semantic misses matter in practice.

## Consequences

- No code or configuration changes until this ADR is accepted.
- Any remote provider must receive only chunks that passed `ISecretRedactor`, as ADR 0005 already requires.
