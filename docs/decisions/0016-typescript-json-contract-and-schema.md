# 0016 TypeScript JSON extraction contract and schema

Status: Accepted

## Context

M1.3 defines extraction records only as C# types. The TypeScript tool is out-of-process and must exchange JSON with the adapter.

## Decision

- The contract source is `tools/typescript-analyzer/schema/extraction.v1.schema.json` (`schemaVersion: 1`).
- The Node tool emits natural keys, evidence, relationships, and diagnostics; it never emits `SymbolId` or `RelationshipId`.
- The adapter deserializes strict DTOs (`UnmappedMemberHandling.Disallow`, case-sensitive string enums via `StrictEnumConverter<T>`) and maps to `CodeExtractionResult`.
- `symbol.accessibility` is an enum in the schema: `"public"`, `"protected"`, `"private"`, or `null`.
- Unit tests keep the schema aligned with the adapter: each schema enum equals its DTO enum exactly; the severity enum equals `AnalysisSeverity`; the accessibility values equal `SymbolAccessibility.Values`, which the mapper also uses; and every other schema name is a member of the matching `Domain.Common` enum. The DTO enums are a subset of the Domain enums by design, so they are not equal to them.

## Consequences

- Contract changes require schema version bumps and coordinated Node + adapter updates.