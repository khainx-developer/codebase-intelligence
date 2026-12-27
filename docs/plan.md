# Implementation Plan

Derived from [codebase-intelligence-platform-architecture.md](../codebase-intelligence-platform-architecture.md). Platform: .NET 10, modular monolith, PostgreSQL.

**Current focus:** M4 Jira and document connectors. The repo management UI is specified in [requirements-repo-management-app.md](requirements-repo-management-app.md) and not yet built. The Jira connector (slice 1), the Markdown document connector (slice 2) and explicit links between issues, git references, documents and code files (slice 3a) are done; the services (slice 4a), the MCP tools (slice 4b), candidate links and source-comment links (slice 3b) are done; symbol-name candidate links (slice 3c) are done; the remaining M4 items are Word and PDF documents. M2 manual agent validation still open. M3 semantic knowledge and retrieval is complete (see [ADR 0022](decisions/0022-m3-retrieval-storage-and-ranking.md), [ADR 0023](decisions/0023-mcp-audit-m3-tool-arguments.md)).

Strategy: vertical slices. The first target is the architecture doc's section 20 slice: two repos indexed, symbol search and dependency lookup exposed via API and MCP, tested with a real agent.

## Decisions to make early (record as ADRs)

- [ ] 0001 Deployment target for v1 (recommend: local / team-hosted via docker compose)
- [x] 0002 Auth for the API/MCP in v1 — REST API keys per workspace ([ADR 0017](decisions/0017-api-key-auth.md)); OIDC later
- [x] 0003 MCP transport — Streamable HTTP only for M2 ([ADR 0003](decisions/0003-mcp-transport.md)); stdio deferred
- [x] 0004 Symbol ID scheme (workspace + repo + documentation-comment ID; version-aware via commit)
- [x] 0005 Embedding provider and dimension ([ADR 0005](decisions/0005-embedding-provider-and-dimension.md))
- [x] 0006 Whether AI interpretations need human approval before reuse ([ADR 0006](decisions/0006-ai-interpretation-approval.md))
- [ ] 0033 Embedding model for semantic retrieval: self-hosted bge-small-en-v1.5 (384-dim) via TEI in docker compose, hashing stays the default ([ADR 0033](decisions/0033-embedding-model-for-semantic-retrieval.md)); batched embedding, Worker backfill, degraded search and per-provider similarity floor are built. Still to do by hand: the `MinVectorSimilarity` sweep and the before and after measurement (numbers kept outside the repo)

## M0 — Solution scaffolding

Goal: empty but correct skeleton that builds, tests, and runs Postgres locally.

- [x] `global.json` pinning .NET 10 SDK; `Directory.Build.props` (net10.0, nullable, warnings as errors, analyzers); `Directory.Packages.props` (CPM)
- [x] `CodebaseIntelligence.slnx` with projects: Api, Application, Domain, Infrastructure, Ingestion, Analysis.Abstractions, Analysis.DotNet, Knowledge, Retrieval, Mcp, Worker (add others when their phase starts)
- [x] Test projects: UnitTests, IntegrationTests (Testcontainers)
- [x] `docker-compose.yml` with Postgres + pgvector image
- [x] `.editorconfig`, `.gitignore`, `dotnet format` check
- [x] CI workflow: build, test, format check
- [x] Health endpoints: `/health` (Postgres readiness) and `/health/live`, verified by a Testcontainers integration test

**Exit:** `dotnet build` and `dotnet test` pass on a clean clone; API starts and connects to Postgres.

## M1 — Phase 1: Repository knowledge foundation

### M1.1 Domain and storage
- [x] Domain: Workspace, Repository, Commit ref, File, Symbol, Relationship, Evidence, KnowledgeVersion, IngestionJob; strongly typed IDs
- [x] EF Core mappings and first migration (workspace-scoped, relationship edge table with origin/confidence/evidence)
- [x] Postgres FTS columns and indexes for files and symbols
- [x] Artifact store abstraction (local filesystem implementation)

### M1.2 Git connector and ingestion
- [x] Workspace and repository registration (API), secured with API keys (ADR [0017](decisions/0017-api-key-auth.md)).
- [x] Git connector: git CLI mirror/fetch, enumerate files at a commit, exclusion rules (ADR 0008)
- [x] Ingestion job pipeline in Worker: job state, checkpoint, retries, idempotent upserts (ADR 0007 file versioning)
- [x] Knowledge version published transactionally per successful run

### M1.3 C# analyzer
- [x] Analysis.Abstractions: extraction result contract (entities, relationships, evidence, diagnostics)
- [x] Roslyn + MSBuildWorkspace loader with failure tolerance
- [x] Extract projects, namespaces, types, members, tests
- [x] Relationships: Defines, Contains, Implements, Inherits, Calls, References, Overrides, DependsOn (project/package)
- [x] Fixture-based tests, determinism test

### M1.4 TypeScript analyzer
- [x] `tools/typescript-analyzer` Node tool emitting the same JSON contract
- [x] .NET adapter that runs it as a bounded child process, validates output
- [x] Extract modules, functions, classes, imports/exports, resolvable calls
- [x] Fixture tests

### M1.5 Query API
- [x] Exact symbol search + FTS search with scope filters
- [x] Get symbol with evidence; bounded dependency lookup (direct and depth-capped transitive)
- [x] Pagination, limits, truncation warnings
- [x] Workspace authorization (API keys)

**Exit:** Index two repositories (one C#, one TypeScript or both) and query files, symbols, dependencies with source evidence.

## M2 — First vertical slice: MCP

(Pulled forward from Phase 4 per architecture section 20.)

- [x] `CodebaseIntelligence.Mcp` host using the official C# MCP SDK
- [x] Tools: `list_repositories`, `search_code`, `get_symbol`, `get_dependencies`
- [x] Caller resolution and workspace authorization; audit log of tool calls
- [x] MCP tests via SDK client; schema and isolation tests
- [ ] Manual validation with one real AI coding agent against the two repos; record findings. Checklist and findings table: [m2-mcp-validation.md](m2-mcp-validation.md). Run by a person with a real agent; not ticked by automated tests.
- [ ] Operational: re-ingest each repo at its current commit before validation. Repos ingested before ADR 0032 have no file content, so indexing skips their files until the same commit is ingested again. Done by the operator; not run by automated tests.

**Exit:** An external agent answers real questions about the indexed repos through MCP with no domain logic in the MCP layer.

## M3 — Phase 2: Semantic knowledge and retrieval

- [x] Chunking strategy for code (symbol-based) and documents (heading-based)
- [x] Embedding abstraction + provider implementation; secret redaction before embedding
- [x] pgvector storage and index
- [x] Hybrid retrieval: exact + FTS + vector + graph expansion, with ranking and dedup
- [x] Module/repository summaries as `AiInferred` interpretations (model, prompt, evidence, status)
- [x] Context builder with token budget, evidence references, gaps and warnings
- [x] Evaluation dataset (questions with expected symbols/docs) and `EvaluationTests` metrics (recall@10 floor **0.6** per [ADR 0022](decisions/0022-m3-retrieval-storage-and-ranking.md))
- [x] MCP: `get_architecture`, `get_knowledge_context`

**Exit:** Natural-language questions return relevant code context with traceable evidence; eval scores tracked.

## M4 — Phase 3: Jira and documents

- [x] Jira connector (auth mode per ADR), issues, epics, links, acceptance criteria, comments in scope ([ADR 0024](decisions/0024-jira-cloud-api-token-auth.md))
- [x] Jira sources per project: admin API and UI to add, edit, disable and delete a source (site, account, project key, token). Tokens are kept in a local DPAPI-protected file, never in the database, logs or responses ([ADR 0035](decisions/0035-per-source-jira-credentials.md), which amends ADR 0024). Windows only; the UI screen is not yet walked through in a browser. Two sites sharing one project key in a workspace is not supported yet.
- [x] Document connector: Markdown; section splitting, versions, hashes ([ADR 0025](decisions/0025-markdown-document-connector.md)). The file-symlink reparse-point test is skipped on machines without the symlink privilege (the directory-link rule is verified).
- [ ] Document connector: Word and PDF
- [x] Canonical entities: Issue, AcceptanceCriterion, Document, Section (Issue and AcceptanceCriterion done with the Jira connector; Document and Section done for M4 slice 2)
- [x] Linking slice 3a: explicit links from Jira keys (commit messages, branch names, PR title and body supplied as input), Markdown documents and sections, and code file paths in documents; evidence on every link, `Origin.SourceLink` ([ADR 0026](decisions/0026-links-reuse-relationship-table.md), [ADR 0027](decisions/0027-link-evidence-record.md))
- [x] Linking slice 3b: candidate links with provenance + confidence and source-comment links ([ADR 0031](decisions/0031-candidate-and-comment-links.md)). Symbol-name matching is not part of this slice.
- [x] Linking slice 3c: symbol-name candidate links. A Jira key and a type name in one document section make a low-confidence candidate for the file that declares the type; ambiguous names are skipped ([ADR 0034](decisions/0034-symbol-name-candidate-links.md)). No new relationship type; the target is the file, not the symbol.
- [x] Cross-source search; issue context assembly (M4 slice 4a: read ports and Application services for requirements, issue context, related issues and documentation, with bounded, redacted, evidence-carrying output; [ADR 0029](decisions/0029-requirements-and-documentation-read-services.md)). Search stays per source type (issues and criteria, documents and sections) with no mixed ranking across the two.
- [x] MCP: `search_requirements`, `get_issue_context`, `get_related_issues`, `search_documentation`, `get_document_section` (slice 4b; audit allowlist in [ADR 0030](decisions/0030-mcp-audit-m4-tool-arguments.md))

**Exit:** A useful, evidence-backed context package for a Jira task.

## M5 — Phase 5: Continuous updates

- [x] Git change detection (commit diff, webhooks/polling); GitHub PR/commit connector ([ADR 0036](decisions/0036-git-change-detection.md), [ADR 0037](decisions/0037-github-pull-requests-and-pat.md))
- [ ] Jira update sync; document version detection
- [ ] Incremental re-analysis: affected-file and affected-relationship resolution
- [ ] Knowledge versioning with staged publication; stale-knowledge metric
- [ ] Job recovery, idempotency tests, failure injection tests

**Exit:** Source changes update only affected knowledge and are visible through MCP.

## M6 — Phase 6: Advanced intelligence

- [ ] `analyze_impact` (transitive dependents, tests, consumers, linked requirements; labels inferred links)
- [ ] `explain_business_logic`
- [ ] Architecture relationship discovery; cross-repository links
- [ ] Bounded on-demand deep analysis with optional persistence as proposed enrichment
- [ ] Enrichment review workflow
- [ ] Automated quality evaluation in CI

## Cross-cutting (start in M0, grow every milestone)

- [ ] Observability (OpenTelemetry tracing/metrics wired in Api; add Worker + custom metrics): ingestion, knowledge quality, and MCP metrics (architecture section 18)
- [ ] Security: secret storage, redaction, exclusion rules, audit, retention policy
- [ ] React + TypeScript knowledge explorer UI (after M2; not on the critical path). Repo management and explorer requirements: [requirements-repo-management-app.md](requirements-repo-management-app.md). Steps 1 to 3 built; AC-1 to AC-7 walked through in the browser on 2026-12-20 (see the screen items below).
  - [x] Scaffold `tools/web` (Vite, React, TypeScript) with `npm run dev`, `build` (tsc then vite build) and `test` (vitest run)
  - [x] Dev-server proxy: `/api/*` to `http://localhost:5088` with the `/api` prefix stripped (verified against a stub API on 5088)
  - [x] API client (`src/api/client.ts`): Bearer header on every request, key supplied by the caller and kept in memory only (SEC-3), typed `ApiError` carrying the HTTP status for 401 vs 404 (SEC-5), base URL defaults to `/api`
  - [x] Vitest unit test for the client (Bearer header, `/api` prefix, no localStorage write, 401 and 404 statuses differ)
  - [x] Admin session: admin secret in React state only, never in browser storage (SEC-2); workspace key kept the same way (SEC-3 as implemented in the client module, not sessionStorage)
  - [x] Workspace create and view (FR-1, FR-2; AC-1 pass in the browser)
  - [x] Repositories: register with the API error text shown on refusal (FR-3), list sorted as the API returns it with cursor paging and a 50/100/200 page size (FR-4), detail with location (FR-5; AC-2 pass in the browser)
  - [x] Ingestion: start at a full 40-character SHA (FR-6), poll every 5 seconds until Succeeded or Failed (FR-7, NFR-4; AC-3 pass in the browser), job list newest first with cursor paging (FR-8; AC-4 pass in the browser)
  - [x] API keys: create with the secret shown once and a copy action (FR-9), list without secrets (FR-10), revoke after a confirmation step (FR-11; AC-5 pass in the browser)
  - [x] 401 and 404 show different messages (SEC-5; AC-6 pass in the browser)
  - [x] Explorer: symbol search (FR-12), file search (FR-13), symbol detail with evidence and origin (FR-14), dependencies at depth 1 to 3 with depth validated in the UI (FR-15), architecture with gaps (FR-16), knowledge context with facts, inferred items and gaps kept apart (FR-17). AC-7 pass for each view; the repository filter list asks for 200 at most (NFR-3)
  - [ ] Truncation warnings from the API shown on screen (AC-7 part): built, but the sample repository never produced a truncated result, so this was not exercised in the manual run
  - [x] After an ingestion job finishes, the repository list and detail reload the last indexed commit (fixed by build and tests only; not re-checked in the browser)
  - [x] Worker starts in Development: knowledge worker resolves its scoped store per poll; `Git:WorkRoot` set in Worker config (verified by a live start)
  - [x] Knowledge indexing reads raw file content from the artifact store, keyed by the new `files.ArtifactSha256` written at ingestion (ADR 0032). Repositories ingested before this change need a re-ingest of the same commit to backfill content. The test-only git blob shim is removed; the knowledge tests run the real path

  - [ ] Admin shell redesign (GAP-3): sign-in with the admin secret only (`GET /workspaces`, 200 signed in, 401 "Admin secret is not valid."), dark sidebar shell, workspace list with cursor paging and search within the loaded page, workspace page with Overview, Projects, Ingestion, API keys and Explorer tabs; the workspace key is created in API keys and held in memory, and no screen asks for a pasted ID. Built; `npm run build` and Vitest pass. Not walked through in the browser, and sign-in with the real admin secret was not exercised.
  - [x] `GET /workspaces` (GAP-3): admin only, cursor paging (default 50, max 200, newest first by CreatedAt then Id), 400 for a bad cursor or limit, 401 without a key, 404 for a workspace key like the other admin routes (integration tests in `WorkspaceListApiTests`)
  - [ ] Screens for FR-1 to FR-17 and SEC-1 to SEC-6 as one item: the items above are done, the two unticked items above are not
- [x] UI backend gaps: `GET /workspaces/{id}/repositories` (GAP-1, service exists), ingestion job list endpoint (GAP-2)
- [ ] Docs: keep this plan and ADRs current

## Risks to watch

| Risk | Mitigation in plan |
|---|---|
| MSBuildWorkspace fragility on real repos | Failure-tolerant loading, diagnostics reported, early test on real repos in M1.3 |
| Unresolved references reduce graph quality | Store confidence, track unresolved-reference metric |
| Embedding misses identifiers | Hybrid retrieval in M3 |
| Scope creep into later phases | Plan-status skill and "current focus" line |
| Dependabot bumps break the build (open PRs #19, #21, #23 fail CI: SYSLIB0066 in unit tests, NU1608 Workspaces version mismatch, TypeScript 7 test failure) | Merge only green bumps; fix or pin the failing ones in their own change |



