# Contributing

Thanks for helping. The project is small and early, so a short issue before a large change saves time.

## Report a bug or ask for a feature

Open a [GitHub issue](https://github.com/khainx-developer/codebase-intelligence/issues) and pick a template. For a bug, give your OS, .NET and Node versions, the command you ran and the output. Remove secrets and real repository names first. Security problems do not go in issues: see [SECURITY.md](SECURITY.md).

## Set up a development copy

You need the .NET 10 SDK (pinned in `global.json`), Node.js 22 or newer, Docker and Git. Integration tests start PostgreSQL with Testcontainers.

```bash
npm ci --prefix tools/typescript-analyzer
docker compose up -d postgres
dotnet build CodebaseIntelligence.slnx
dotnet test --solution CodebaseIntelligence.slnx
dotnet format CodebaseIntelligence.slnx --verify-no-changes
```

`dotnet test` fails, rather than skips, when Node 22+, the analyzer's `node_modules` or Docker is missing. For changes under `tools/typescript-analyzer`, also run `npm test` in that directory.

## Project structure

| Folder | What it holds |
|---|---|
| `src/` | Production projects: Domain, Application, Infrastructure, connectors, analyzers, Api, Mcp, worker |
| `tests/` | Unit, integration and evaluation tests |
| `tools/typescript-analyzer/` | The Node analyzer behind a stable JSON contract |
| `docs/` | The implementation plan and `decisions/` (one ADR per file) |

Layer rules and the full design: [AGENTS.md](AGENTS.md) and [the architecture document](codebase-intelligence-platform-architecture.md).

## Send a pull request

1. Branch from `main`. Keep the change small and on one topic; do not refactor unrelated code.
2. Check [docs/plan.md](docs/plan.md) for the current phase. Later-phase features are not built early.
3. Write or extend a test, then the code. A bug fix starts with a failing test when practical.
4. Run the build, tests and format check above and fix every failure. Do not skip or delete a test to get green.
5. Update `docs/plan.md` checkboxes and add an ADR in `docs/decisions/` (`NNNN-title.md`) when you settle a design question.
6. Search your diff for real names, keys, URLs and secrets. Examples and tests use placeholders only.
7. Open the PR and fill in the template. CI runs build, tests and the format check.

Commit messages are short imperative sentences, with `(#PR)` added on merge.

## Conventions

The full rules are in [AGENTS.md](AGENTS.md). The ones people trip on:

- Dependency direction: Domain depends on nothing, Application on Domain, everything else inward. Connectors and analyzers never reference each other.
- MCP tools, controllers and connectors only call Application services. No ingestion, SQL or ranking logic there.
- Every record is workspace-scoped and carries provenance. Facts and AI-generated output are stored separately.
- Jobs are idempotent: deterministic IDs and upserts.
- Never edit an applied EF migration or hand-edit `package-lock.json`.
- No new infrastructure or package dependency unless a maintainer agreed to it in an issue.

## AI-assisted contributions

Using an AI tool to write code or text is fine. You remain responsible for every line you submit.

- Say in the PR description that AI helped, and which tool, in one line.
- Read, run and understand the change before you open the PR. Do not submit output you could not explain in review.
- The rules in [AGENTS.md](AGENTS.md) apply to AI agents and to people alike.
- Do not paste secrets, private code or real project names into an AI tool or into the PR.

## Code of conduct

Participation is governed by the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

By contributing you agree that your work is released under the [MIT License](LICENSE).
