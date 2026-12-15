# Implementation Plan

Derived from [codebase-intelligence-platform-architecture.md](../codebase-intelligence-platform-architecture.md). Platform: .NET 10, modular monolith, PostgreSQL.

**Current focus:** M2 First vertical slice MCP (in progress: MCP host, four tools, workspace auth and audit implemented and the full test suite passes; committing, PR with CI, independent review and the human-run manual agent validation are still open; M1.5 done per ADRs [0017](decisions/0017-api-key-auth.md) and [0018](decisions/0018-query-api-paging-fts-depth.md); M1.4 done; M0 leftovers: structured logging config, Worker telemetry)

Strategy: vertical slices. The first target is the architecture doc's section 20 slice: two repos indexed, symbol search and dependency lookup exposed via API and MCP, tested with a real agent.

## Decisions to make early (record as ADRs)

- [ ] 0001 Deployment target for v1 (recommend: local / team-hosted via docker compose)
- [x] 0002 Auth for the API/MCP in v1 — REST API keys per workspace ([ADR 0017](decisions/0017-api-key-auth.md)); OIDC later
- [x] 0003 MCP transport — Streamable HTTP only for M2 ([ADR 0003](decisions/0003-mcp-transport.md)); stdio deferred
- [x] 0004 Symbol ID scheme (workspace + repo + documentation-comment ID; version-aware via commit)
- [ ] 0005 Embedding provider and dimension (provider-neutral abstraction; pick one default)
- [ ] 0006 Whether AI interpretations need human approval before reuse (recommend: stored as `proposed`, excluded from default results until accepted)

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
- [ ] Manual validation with one real AI coding agent against the two repos; record findings

**Exit:** An external agent answers real questions about the indexed repos through MCP with no domain logic in the MCP layer.

## M3 — Phase 2: Semantic knowledge and retrieval

- [ ] Chunking strategy for code (symbol-based) and documents (heading-based)
- [ ] Embedding abstraction + provider implementation; secret redaction before embedding
- [ ] pgvector storage and index
- [ ] Hybrid retrieval: exact + FTS + vector + graph expansion, with ranking and dedup
- [ ] Module/repository summaries as `AiInferred` interpretations (model, prompt, evidence, status)
- [ ] Context builder with token budget, evidence references, gaps and warnings
- [ ] Evaluation dataset (questions with expected symbols/docs) and `EvaluationTests` metrics
- [ ] MCP: `get_architecture`, `get_knowledge_context`

**Exit:** Natural-language questions return relevant code context with traceable evidence; eval scores tracked.

## M4 — Phase 3: Jira and documents

- [ ] Jira connector (auth mode per ADR), issues, epics, links, acceptance criteria, comments in scope
- [ ] Document connector: Markdown first, then Word/PDF; section splitting, versions, hashes
- [ ] Canonical entities: Issue, AcceptanceCriterion, Document, Section
- [ ] Linking: explicit Jira keys (commits, branches, PRs), doc links, source comments; candidate links with provenance + confidence
- [ ] Cross-source search; issue context assembly
- [ ] MCP: `search_requirements`, `get_issue_context`, `get_related_issues`, `search_documentation`, `get_document_section`

**Exit:** A useful, evidence-backed context package for a Jira task.

## M5 — Phase 5: Continuous updates

- [ ] Git change detection (commit diff, webhooks/polling); GitHub PR/commit connector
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
- [ ] React + TypeScript knowledge explorer UI (after M2; not on the critical path)
- [ ] Docs: keep this plan and ADRs current

## Risks to watch

| Risk | Mitigation in plan |
|---|---|
| MSBuildWorkspace fragility on real repos | Failure-tolerant loading, diagnostics reported, early test on real repos in M1.3 |
| Unresolved references reduce graph quality | Store confidence, track unresolved-reference metric |
| Embedding misses identifiers | Hybrid retrieval in M3 |
| Scope creep into later phases | Plan-status skill and "current focus" line |



