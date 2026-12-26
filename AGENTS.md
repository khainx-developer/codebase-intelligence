# AGENTS.md

Guidance for AI coding agents working in this repository. Read this first.

## Project

Codebase Intelligence Platform: a .NET 10 knowledge system that ingests repositories (later Jira and docs), extracts structured code facts, stores them with provenance, and serves them to AI agents via MCP.

- Architecture source of truth: [codebase-intelligence-platform-architecture.md](codebase-intelligence-platform-architecture.md)
- Implementation plan and current status: [docs/plan.md](docs/plan.md)
- Decisions log: [docs/decisions/](docs/decisions/) (one ADR per file, `NNNN-title.md`)

## Stack

- .NET 10 SDK, C# 14, `net10.0`, nullable enabled, warnings as errors
- ASP.NET Core (API), Worker Service (background jobs), modular monolith
- Roslyn + MSBuildWorkspace for C# analysis; TypeScript analyzer is a separate Node process behind a stable JSON contract (`tools/typescript-analyzer/`)
- PostgreSQL + EF Core (Npgsql), pgvector, Postgres full-text search
- Official C# MCP SDK (`ModelContextProtocol` packages)
- Tests: xunit v3, Testcontainers for PostgreSQL integration tests
- Solution file: `CodebaseIntelligence.slnx`; Central Package Management (`Directory.Packages.props`)

## Layout

```
src/        production projects (see docs/plan.md for the full list)
tests/      UnitTests, IntegrationTests, EvaluationTests
tools/      typescript-analyzer (Node)
docs/       plan.md, decisions/
.claude/skills/   project skills (see below)
```

## Commands

```
npm ci --prefix tools/typescript-analyzer   # Node 22+ required before .NET tests that run the TS analyzer
dotnet build CodebaseIntelligence.slnx
dotnet test --solution CodebaseIntelligence.slnx   # Microsoft.Testing.Platform runner (global.json)
dotnet format CodebaseIntelligence.slnx --verify-no-changes
docker compose up -d postgres      # local Postgres with pgvector
```

Working-copy line endings are CRLF (`.gitattributes`, `.editorconfig`). Coding tools write LF, so convert new files to CRLF before the `dotnet format` gate.

EF migrations: this repo has no local dotnet-ef tool manifest, and `dotnet tool restore` does not provide it. Use the global `dotnet-ef` (10.x). Check that a generated migration does not drop and re-add a renamed column; hand-edit it to `RenameColumn` if it does.

For `tools/typescript-analyzer`, use Node.js 22 or later, run `npm ci` (never hand-edit `package-lock.json`), and run `npm test` in that directory when changing the Node tool.

`dotnet test` **fails** (it does not skip) when Node 22+ or `tools/typescript-analyzer/node_modules` is missing; run `npm ci --prefix tools/typescript-analyzer`.

Always build and run relevant tests before declaring work done. If a command cannot run, say so; do not claim success.

## Architecture rules (non-negotiable)

1. **Dependency direction:** `Domain` depends on nothing. `Application` depends on `Domain`. Infrastructure, connectors, analyzers, API, MCP depend inward. Connectors and analyzers never reference each other.
2. **MCP is an interface only.** `CodebaseIntelligence.Mcp` tool handlers call Application services and map results. No ingestion, indexing, SQL or ranking logic in MCP tools, controllers, or connectors.
3. **Facts vs interpretations.** Deterministic extraction (Roslyn, git, Jira API) and AI-generated output are stored distinctly (`Origin` field). Never overwrite a fact with generated text.
4. **Provenance on everything.** Every entity and relationship carries evidence: repository, commit SHA, path, line range (or Jira key / document version). Line ranges are commit-scoped.
5. **Workspace scoping.** Every record has a `WorkspaceId` (and `RepositoryId` where applicable). Every query filters by it; authorization is applied before retrieval, not after.
6. **Idempotent processing.** Jobs can be retried without duplicates. Use deterministic IDs and upserts. Publish knowledge versions transactionally.
7. **Bounded outputs.** API/MCP responses have limits, pagination, truncation flags, and warnings. No full-source dumps by default.
8. **Secrets.** Never log or embed credentials. Redact secrets before sending content to any external model.
9. **No premature infrastructure.** No graph DB, search engine, or message broker until the plan says so. Relationships are relational edge tables.

## Code conventions

- File-scoped namespaces, primary constructors where they help, `sealed` by default, records for immutable DTOs/value objects.
- Async all the way, accept `CancellationToken` on every I/O method and pass it through.
- Use `TimeProvider`, not `DateTime.UtcNow`. Use `ILogger<T>` with structured logging (message templates, no string interpolation).
- Options pattern with validation (`ValidateOnStart`) for configuration.
- Strongly typed IDs for entity identifiers.
- EF Core: configuration via `IEntityTypeConfiguration<T>`; migrations live in Infrastructure; never edit an applied migration.
- Public contracts between modules live in `*.Abstractions` or `Application`; keep implementations `internal` where possible.
- Don't add comments that restate the code. Comment the why.
- Keep changes small and focused; do not refactor unrelated code.

## Testing expectations

- Unit tests for domain logic, ID generation, ranking, context budgeting.
- Analyzer tests use small fixture projects under `tests/**/Fixtures/` and assert extracted symbols and relationships.
- Integration tests use Testcontainers PostgreSQL; no mocking the database.
- Every new MCP tool needs a test proving it delegates to the Application layer and respects workspace authorization.
- Bug fix = failing test first when practical.

## Skills

Project skills in `.claude/skills/`. Use them when the task matches:

| Skill | Use for |
|---|---|
| `dotnet-module` | Adding a new project/module to the solution correctly |
| `roslyn-analyzer` | Extending C# analysis (new entity or relationship kind) |
| `add-connector` | Adding a source connector (Git, Jira, GitHub, documents) |
| `add-mcp-tool` | Exposing a new capability through MCP and the API |
| `ef-migration` | Changing the PostgreSQL schema |
| `plan-status` | Updating docs/plan.md after finishing work |

## Working agreements

- Check [docs/plan.md](docs/plan.md) for the current phase; do not build later-phase features early.
- When a design question from section 21 of the architecture doc is resolved, record it as an ADR.
- Update the task checkboxes in docs/plan.md when you complete work.
- Ask before: adding a new infrastructure dependency, changing the canonical model, or deviating from the architecture doc.

