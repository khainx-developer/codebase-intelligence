# 0012 TypeScript compiler pinning and tsconfig handling

Status: Accepted

## Context

Analyzed repositories may ship `tsconfig.json` files with different compiler options. Reproducible extraction requires a pinned compiler for the tool itself.

## Decision

- Pin the `typescript` package to an exact version in `tools/typescript-analyzer/package-lock.json`.
- Read each analyzed repository's `tsconfig.json` only to build `ts.createProgram`; never modify configs on disk.
- When a tsconfig fails to parse, emit a warning and analyze affected files with default options (`allowJs`, `skipLibCheck`, no emit).

## Consequences

- Extraction reflects TypeScript's resolver for the checkout at analysis time, without running installs in the analyzed repo.