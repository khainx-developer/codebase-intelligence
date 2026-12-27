# Codebase Intelligence Platform

[![ci](https://github.com/khainx-developer/codebase-intelligence/actions/workflows/ci.yml/badge.svg)](https://github.com/khainx-developer/codebase-intelligence/actions/workflows/ci.yml) [![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A knowledge layer that AI coding agents can query, so they don't have to rediscover a system from raw source files every time.

The platform ingests software repositories (and later Jira issues and engineering documents), extracts structured facts about them, stores those facts with provenance, and serves them to AI agents through the [Model Context Protocol (MCP)](https://modelcontextprotocol.io).

## The idea

Asking an agent "what do I need to know before changing `PaymentService`?" usually means it greps, opens files, and guesses at relationships. The platform answers that question ahead of time and returns evidence:

- **Symbols and relationships** extracted deterministically from code (classes, methods, calls, implements, tests covering code).
- **Provenance** on every fact: repository, commit, file path, and line range.
- **Bounded, focused answers** through a small set of MCP tools, with limits and truncation flags rather than full source dumps.
- **Workspace isolation**: every record and query is scoped to a workspace, and authorization is applied before retrieval.

Typical questions it should answer:

- Where is a business rule implemented?
- What could be affected if a method or interface changes?
- Which tests and dependencies relate to this symbol?
- What context should an agent gather before implementing a Jira story?

## Principles

1. **Facts before generated explanations.** Parsers, compiler APIs, git, and source-system APIs produce facts. An LLM may interpret or summarise, but its output is stored separately and never overwrites a fact.
2. **Connected, not just searchable.** Relationships such as `File DEFINES Symbol`, `Symbol CALLS Symbol`, and `Test COVERS Symbol` are first-class edges. A vector index alone is not enough.
3. **Provenance everywhere.** Every entity and relationship points back to its evidence.
4. **Incremental and idempotent.** Re-processing a job must not create duplicates; only affected knowledge is updated.
5. **MCP is an interface only.** MCP tools call application services and map results. Ingestion, indexing, SQL, and ranking live outside the MCP layer.
6. **No premature infrastructure.** PostgreSQL with pgvector and full-text search, relational edge tables, and no graph or search engine until the plan calls for one.

## Architecture at a glance

```
Sources                 Analysis                     Storage              Access
-------                 --------                     -------              ------
Git repositories  -->   C# analyzer (Roslyn)    -->  PostgreSQL       -->  REST API
                        TypeScript analyzer    -->  (facts + edges       MCP server
Jira (planned)    -->   (Node, JSON contract)        + provenance)        (AI agents)
Documents (planned) ->  Jira / docs connectors
```

The solution is a .NET 10 modular monolith:

- `src/` production projects: Domain, Application, Infrastructure, connectors and analyzers, Api, Mcp, and a background worker.
- `tools/typescript-analyzer/` a Node process behind a stable JSON contract.
- `tests/` unit, integration (Testcontainers PostgreSQL), and evaluation tests.
- `docs/` the plan, the architecture decisions log, and the ADRs.

Dependency direction is strict: Domain depends on nothing, Application depends on Domain, and everything else depends inward. Connectors and analyzers never reference each other.

## Documentation

- [Architecture and product direction](codebase-intelligence-platform-architecture.md): the full design, including principles, scenarios, and open questions.
- [Implementation plan and status](docs/plan.md): milestones, current phase, and task checkboxes.
- [Decisions log](docs/decisions/): one ADR per file.
- [CONTRIBUTING.md](CONTRIBUTING.md): how to set up, test and send a pull request.
- [AGENTS.md](AGENTS.md): guidance for AI coding agents working in this repository.
- [SECURITY.md](SECURITY.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

## Getting started

Prerequisites: .NET 10 SDK, Node.js 22+, Docker.

```bash
npm ci --prefix tools/typescript-analyzer   # required before the .NET tests that run the TS analyzer
docker compose up -d postgres               # local PostgreSQL with pgvector
dotnet build CodebaseIntelligence.slnx
dotnet test --solution CodebaseIntelligence.slnx
```

`dotnet test` fails, rather than skipping, when Node 22+, the analyzer's `node_modules`, or Docker is unavailable.

### Two ways to run the release

Both use the same `.env` (copy `.env.example` and set `ADMIN_KEY_HASH`). Postgres and TEI (bge-small-en-v1.5) always run in Docker.

| | `scripts/docker.sh` | `scripts/host.sh` |
|---|---|---|
| Where the API, Worker and web app run | Docker containers | This machine |
| Repositories | Git URLs, or folders mounted in `docker-compose.override.yml` | Git URLs, or Windows folders such as `D:\work\...` |
| Use it for | Everything runs the same way on any machine | .NET Framework and Windows-only projects |

```bash
# Docker: everything in containers
scripts/docker.sh up        # builds the images, starts the stack, waits for the API
scripts/docker.sh down      # stops it and keeps the data

# Host: the apps run here
dotnet build CodebaseIntelligence.slnx -p:UseArtifactsOutput=true   # once, before the first run
scripts/host.sh up          # starts Postgres and TEI, then the API, Worker and web app
scripts/host.sh down        # stops the apps; Postgres and TEI keep running
```

- Web app: http://localhost:5173 (sign in with the admin secret). API: http://localhost:5088.
- Run only one mode at a time. Each script stops the other mode's API, Worker and web app before it starts.
- `status` and `logs` (in both scripts) show what is running. Host logs are in `data/host/`.
- For host mode, set `LOCAL_REPO_ROOT` in `.env` (for example `D:\work\projects`). The API can then register repositories from that folder.
- The first Docker `up` downloads the TEI model and builds the images, which takes a while.
- The API and Worker always use TEI in both modes. The GPU is not used unless you switch to a CUDA TEI image.

Host mode needs the .NET 10 SDK, Node 22 or later, and `npm ci --prefix tools/typescript-analyzer` run once.

### Development (only Postgres in Docker)

To run the API, Worker and web app yourself from an IDE or with `dotnet run`, start just the database:

```bash
scripts/development.sh up     # Postgres on localhost:5432, the default in appsettings
scripts/development.sh down   # stops it and keeps the data
```

## Status

The project is built in milestones. See [docs/plan.md](docs/plan.md) for what is complete and what is in progress.

## Contributing

Bug reports and feature requests go in [GitHub issues](https://github.com/khainx-developer/codebase-intelligence/issues) (templates are provided). Pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) has the steps and [AGENTS.md](AGENTS.md) has the layering and code rules. Report security problems as described in [SECURITY.md](SECURITY.md). Participation follows the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

[MIT](LICENSE).
