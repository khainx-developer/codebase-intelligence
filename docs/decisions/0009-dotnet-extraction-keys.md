# 0009 .NET analyzer extraction keys and methods

Status: Accepted

## Context

ADR 0004 assigns each analyzer a stable symbol key before `SymbolId` hashing. C# has Roslyn documentation-comment IDs for most declarations, but projects, packages and some unresolved targets need repository-local keys.

## Decision

- **Project:** `project:{repository-relative-path}` (forward slashes).
- **Package:** `package:{normalized-nuget-id}` (lowercase).
- **Project file target not in the discovery set:** `project-file:{repository-relative-path}`.
- **Fallback symbol:** `S:{qualified-display-name}` when Roslyn returns no documentation-comment ID.
- **Extraction methods:** `roslyn-semantic` for declarations and semantic relationships; `msbuild-project-xml` for project and package facts read from `.csproj` before workspace load.

## Consequences

- TypeScript and other analyzers keep their own key rules in separate ADRs; persistence still uses ADR 0004 `SymbolId` hashes.
- External relationship targets use the same key strings whether or not a matching symbol was extracted (framework members, packages, unresolved types).