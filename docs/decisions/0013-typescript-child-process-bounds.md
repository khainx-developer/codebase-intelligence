# 0013 TypeScript analyzer child process invocation and bounds

Status: Accepted

## Context

The .NET adapter runs the Node CLI with stdout JSON only. Hostile or broken repos must not hang workers or exhaust memory.

## Decision

- Defaults: **120 s** timeout and **16 MiB** stdout cap; configurable via `TypeScriptAnalyzer` options with `ValidateOnStart`.
- Invoke `node` with `ArgumentList` (no shell), cleared environment plus an allow-list for `PATH`, system roots, home and temp variables.
- On timeout, output limit, missing Node, non-zero exit, or invalid JSON: return a single **Error** diagnostic and empty symbols/relationships (no throw except `OperationCanceledException` and `DirectoryNotFoundException`).
- Kill the entire process tree on timeout, cancellation, or oversize output.

## Consequences

- Diagnostic codes are stable: `timeout`, `output-too-large`, `node-missing`, `node-exit`, `invalid-output`.