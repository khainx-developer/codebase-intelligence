# 0014 TypeScript analyzer adapter project location

Status: Accepted

## Context

The platform modular monolith keeps analyzers separate from ingestion and infrastructure.

## Decision

- Place the adapter in `src/CodebaseIntelligence.Analysis.TypeScript`.
- It references only `CodebaseIntelligence.Analysis.Abstractions` and `CodebaseIntelligence.Domain`.
- Register via `AddTypeScriptAnalysis`; Worker wiring is deferred to a later milestone.

## Consequences

- Architecture tests enforce the same inward dependency rules as `Analysis.DotNet`.