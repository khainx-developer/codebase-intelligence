# 0010 TypeScript analyzer extraction keys and methods

Status: Accepted

## Context

ADR 0004 assigns `SymbolId` from repository-local keys. TypeScript has no Roslyn documentation IDs; the Node tool and adapter must agree on key strings and extraction method names. The C# analyzer uses `package:{lowercase nuget id}` for NuGet packages (ADR 0009). There is no `Exports` relationship type in the canonical model.

## Decision

- **Module:** `module:{repository-relative-path}` (forward slashes, file extension included).
- **Declaration:** `ts:{path}#{qualified}` where qualified uses `Class#member` for instance members, `Class.member` for static members, and `Class#constructor` for constructors.
- **Project:** `project:{repository-relative path of package.json}` (disjoint from C# `.csproj` paths).
- **npm package:** `npm:{lowercase name}` for `Package` symbols, `Imports` targets, and `DependsOn` targets (does not use `package:`; that prefix remains NuGet-only in `Analysis.DotNet`).
- **Unresolved module file:** `module-file:{path-without-extension}`.
- **External package member (calls):** `npm:{lowercase name}#{qualified}`.
- **Node built-in import:** `node-builtin:{name}`.
- **Extraction methods:** `typescript-syntax`, `typescript-checker`, `package-json`.
- **`Imports` resolution:** the adapter resolves an `Imports` edge to a `TargetSymbolId` only when `targetKey` starts with `module:`; all other import targets stay external keys even when a matching `Package` symbol exists.
- **Export status:** carried on `symbol.accessibility` as `"public"` / `"private"` for top-level `Function`, `Class`, and const-function symbols in ES modules; `"public"` when exported (export modifier, `export { }`, or `export default` / `export =` target name); `"private"` when not; `null` in scripts and CommonJS where export status is unknown. Class members use explicit modifiers or `null`. Re-exports (`export … from`) remain `Imports` edges only. Only export status is stored, not the exported alias name. This supersedes the earlier decision that export status is not persisted.
- **Standard lib calls:** callees resolved to `lib.*.d.ts` are skipped (no edge, no external key).

## Consequences

- The adapter maps keys to `SymbolId`/`RelationshipId` with the same helpers as the .NET analyzer.
- npm and NuGet package keys cannot collide across analyzers.