# 0015 TypeScript adapter solution entry

Status: Accepted

## Context

The solution lists .NET projects under `/src/`. The Node tool is not an MSBuild project.

## Decision

- Add `CodebaseIntelligence.Analysis.TypeScript` to `CodebaseIntelligence.slnx` immediately after `Analysis.DotNet`.
- Do **not** add `tools/typescript-analyzer` to the solution.

## Consequences

- `dotnet build`/`dotnet test` at the solution level compile the adapter; Node tests run via `npm test` in the tool directory (and in CI before .NET tests).