# 0011 Node.js runtime and analyzer bundling

Status: Accepted

## Context

The TypeScript analyzer runs as a separate Node process from the .NET adapter and Worker hosts.

## Decision

- Require **Node.js 22 LTS or later** (enforced at CLI startup, exit code 3 when below 22).
- Run from source under `tools/typescript-analyzer` with `npm ci`; **no bundling** step.
- CI and developers install dependencies via the committed lockfile.
- .NET unit tests that need Node or `tools/typescript-analyzer/node_modules` call a preflight check (`EnsureNodeToolReady`) and **fail with an actionable message** when Node is missing, Node is below 22, or dependencies were not installed. Tests **never skip** when prerequisites are missing.

## Consequences

- Machines that run analysis must have Node on `PATH`; this is documented in AGENTS.md.
- `dotnet test` fails (it does not skip) when Node 22+ or analyzer `node_modules` is missing; run `npm ci --prefix tools/typescript-analyzer`.