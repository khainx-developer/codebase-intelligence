# Codebase Intelligence Platform
## Product Vision, Architecture, and Technical Direction

**Document status:** Initial architecture proposal  
**Version:** 0.1

## 1. Executive Summary

The Codebase Intelligence Platform continuously builds and maintains a connected knowledge model from software repositories, Jira projects, and engineering documentation.

It goes beyond source-code indexing and conventional retrieval-augmented generation (RAG). The platform extracts structured facts from source code, understands relationships between code and engineering artifacts, enriches that information with AI-assisted analysis, and makes the resulting knowledge available to external AI agents through the Model Context Protocol (MCP).

The platform supports multiple repositories and projects. It should answer questions such as:

- Where is a particular business rule implemented?
- Which classes, services, APIs, and tests are related to a Jira story?
- What could be affected if a method, interface, or module changes?
- Which technical documents describe a component or workflow?
- Why was a particular implementation introduced?
- What context should an AI coding agent retrieve before implementing a task?

> Build a continuously evolving engineering knowledge layer that AI agents can query, rather than requiring every agent to rediscover the system from raw source material.

The platform combines deterministic engineering analysis with AI-assisted interpretation. It should not depend on an LLM to infer every fact about a codebase.

## 2. Product Vision

### 2.1 Vision

Create a reliable, continuously updated knowledge system that understands relationships between:

- Source code and software structure.
- Repositories and shared components.
- Business requirements and Jira work items.
- Architecture and technical documentation.
- Pull requests, commits, and implementation history.
- Tests and the behavior they verify.

The platform acts as a knowledge provider for AI coding agents and engineering tools.

### 2.2 Goals

1. Support multiple repositories within one platform.
2. Build repository-specific knowledge while allowing cross-repository relationships.
3. Analyze source code structurally, starting with C#/.NET and TypeScript.
4. Ingest Jira issues and engineering documents.
5. Connect requirements, documentation, code symbols, tests, commits, and pull requests.
6. Keep knowledge current through incremental updates.
7. Expose focused, evidence-backed MCP tools for external AI agents.
8. Support both fast retrieval from prebuilt knowledge and deeper on-demand analysis.
9. Preserve provenance so consumers can inspect where a fact came from.
10. Provide a foundation for more languages, data sources, and analysis capabilities.

### 2.3 Non-goals for initial versions

- Training or fine-tuning a foundation model.
- Replacing IDE language services or compilers.
- Replacing Jira, GitHub, or document management systems.
- Automatically modifying source code.
- Guaranteeing every AI-generated interpretation is correct.
- Building a general-purpose autonomous agent platform.
- Requiring a dedicated graph or vector database from day one.

## 3. Core Design Principles

### 3.1 Structured facts before generated explanations

Use parsers, compiler APIs, repository metadata, and source-system APIs to extract facts wherever possible. Use LLMs for interpretation, summarization, classification, and ambiguous relationships.

For example:
- A compiler or parser identifies a class and its methods.
- Static analysis identifies a method invocation or type reference.
- Git identifies a commit and changed files.
- Jira provides issue descriptions and links.
- An LLM may explain a service's likely business responsibility or summarize a complex workflow.

The system must distinguish extracted facts from AI-generated interpretations.

### 3.2 Knowledge is connected, not just searchable

A vector index is useful for semantic retrieval, but it is not a complete knowledge model.

Represent explicit relationships such as:

- `Project CONTAINS Repository`
- `Repository CONTAINS File`
- `File DEFINES Symbol`
- `Symbol CALLS Symbol`
- `Symbol IMPLEMENTS Interface`
- `Symbol DEPENDS_ON Symbol`
- `Test COVERS Symbol`
- `JiraIssue RELATES_TO Symbol`
- `Document DESCRIBES Component`
- `PullRequest CHANGES File`
- `Commit INTRODUCES Change`

Relationships should include evidence and confidence where appropriate.

### 3.3 Incremental processing

Do not reprocess every repository whenever a small change occurs. Detect changed inputs, determine affected knowledge, and update only relevant portions.

### 3.4 Evidence and provenance

Every important knowledge item should retain its origin, such as repository, commit, file path, line range, Jira issue, document version, or analysis run.

AI-generated summaries should link to supporting evidence. The platform should communicate uncertainty rather than present inferred information as fact.

### 3.5 Multi-repository by design

A repository has its own identity, configuration, indexing state, and knowledge scope. An organization or workspace can connect multiple repositories and shared engineering sources.

Cross-repository relationships should be explicit and traceable.

### 3.6 MCP is an access interface, not the knowledge engine

The MCP server exposes platform capabilities. It should not contain ingestion, indexing, or knowledge-generation logic. The same capabilities should also be usable through internal services and, where useful, a REST API or UI.

## 4. Main User Scenarios

### 4.1 Prepare context for a Jira task

An AI coding agent receives a Jira issue such as `PAY-123`. It asks the platform to:

1. Retrieve the issue and acceptance criteria.
2. Find related issues and technical documents.
3. Identify likely related modules and code symbols.
4. Retrieve dependencies and relevant tests.
5. Build a concise, evidence-backed context package.

The agent uses this context to plan its implementation.

### 4.2 Explain business logic

A developer asks:

> Where is the payment fee calculated, and what rules affect the result?

The platform searches relevant symbols and documents, follows code relationships, retrieves related requirements, and returns an explanation with source references.

### 4.3 Analyze change impact

A developer asks:

> What could be affected if `PaymentService.CalculateFee()` changes?

The platform retrieves direct and transitive dependencies, related interfaces, tests, API consumers, and linked requirements. It presents the known impact scope and labels incomplete or inferred relationships.

### 4.4 Understand an unfamiliar repository

A developer asks for the architecture and responsibilities of the main modules. The platform combines extracted project structure, dependency relationships, documentation, and AI-generated summaries to produce a navigable overview.

### 4.5 Keep knowledge current

A pull request is merged. The platform detects changed files, updates affected symbols and relationships, refreshes relevant summaries, and publishes a new knowledge version.

## 5. High-Level Architecture

```mermaid
flowchart TD
    subgraph Sources["Engineering Sources"]
        Git["Git Repositories"]
        Jira["Jira"]
        Docs["Documents"]
        GitHub["GitHub PRs and Commits"]
    end

    subgraph Ingestion["Connectors and Ingestion"]
        Connectors["Source Connectors"]
        Detect["Change Detection"]
        Normalize["Normalization"]
    end

    subgraph Processing["Knowledge Processing"]
        Parse["Language Parsers and Compiler Analysis"]
        Extract["Metadata and Relationship Extraction"]
        AI["AI-assisted Understanding"]
        Enrich["Knowledge Enrichment"]
    end

    subgraph Platform["Knowledge Platform"]
        Model["Canonical Knowledge Model"]
        Graph["Relationship and Dependency Model"]
        Retrieval["Hybrid Retrieval and Context Builder"]
        Version["Knowledge Versioning and Provenance"]
    end

    subgraph Storage["Storage"]
        Relational["Relational Metadata"]
        Vector["Vector Index"]
        Search["Full-text Index"]
        Artifacts["Raw and Derived Artifacts"]
    end

    subgraph Access["Access Interfaces"]
        MCP["MCP Server"]
        API["Platform API"]
        UI["Knowledge Explorer"]
    end

    Agents["External AI Agents"]

    Git --> Connectors
    Jira --> Connectors
    Docs --> Connectors
    GitHub --> Connectors
    Connectors --> Detect --> Normalize
    Normalize --> Parse
    Normalize --> Extract
    Normalize --> AI
    Parse --> Enrich
    Extract --> Enrich
    AI --> Enrich
    Enrich --> Model
    Model --> Graph
    Model --> Version
    Model --> Relational
    Model --> Vector
    Model --> Search
    Model --> Artifacts
    Graph --> Retrieval
    Version --> Retrieval
    Relational --> Retrieval
    Vector --> Retrieval
    Search --> Retrieval
    Artifacts --> Retrieval
    Retrieval --> MCP
    Retrieval --> API
    Retrieval --> UI
    MCP --> Agents
```

### 5.1 Architectural layers

| Layer | Responsibility |
|---|---|
| Source Connectors | Connect to Git, Jira, GitHub, and document sources |
| Ingestion | Detect changes, fetch content, normalize source data |
| Processing | Parse code, extract metadata, analyze relationships, run AI enrichment |
| Knowledge Model | Represent entities, relationships, evidence, and versions |
| Storage | Persist metadata, graph relationships, vectors, text, and artifacts |
| Retrieval | Search, traverse relationships, rank evidence, assemble context |
| Access | Expose MCP tools, APIs, and a knowledge exploration UI |

## 6. Source Connectors and Ingestion

### 6.1 Initial sources

**Code repositories**
- Git repositories.
- Repository branches and commits.
- Solution and project files.
- Source files and tests.
- Build metadata where available.

**Jira**
- Projects, epics, stories, tasks, and bugs.
- Descriptions and acceptance criteria.
- Issue links and parent-child relationships.
- Comments and relevant change history, subject to access permissions.

**Engineering documents**
- Markdown, PDF, and Word documents.
- Architecture decision records.
- API specifications.
- Technical design documents.

**GitHub**
- Pull requests.
- Changed files.
- Commit references.
- Review and merge metadata, subject to access permissions.

### 6.2 Connector contract

Each connector should implement a consistent lifecycle:

- Validate connection and permissions.
- Discover available sources.
- Perform initial synchronization.
- Detect or receive source changes.
- Fetch changed content.
- Normalize source-specific data.
- Record source identity and version.
- Report synchronization status and errors.

Connectors should be replaceable and should not own knowledge-domain rules.

### 6.3 Change detection

Prefer source-native change mechanisms where available:

- Git commit comparison and webhooks.
- Jira updated timestamps, pagination, and webhooks where available.
- GitHub webhooks or API polling.
- Document version identifiers or content hashes.

Polling can be a fallback. Track synchronization checkpoints and support safe retries.

## 7. Code Intelligence

Code intelligence is foundational and should rely on language-aware analysis rather than treating source files as plain text.

### 7.1 Initial language support

1. C# / .NET
2. TypeScript
3. Additional languages through future language adapters

### 7.2 C# analysis

Potential technologies and techniques:

- Roslyn compiler APIs.
- MSBuild Workspace for loading solutions and projects.
- Syntax trees for structural extraction.
- Semantic models for symbol resolution.
- Symbol references and invocation analysis.
- Project and assembly references.
- XML documentation and attributes.
- Test framework and test-to-code relationships where detectable.

### 7.3 TypeScript analysis

Potential technologies and techniques:

- TypeScript Compiler API.
- AST traversal.
- Symbol and type information.
- Import/export relationships.
- Function and method calls where resolvable.
- Project configuration and module boundaries.
- Test framework conventions.

### 7.4 Extracted code entities

The initial model may include:

- Repository, Project, Module, Directory, File.
- Namespace, Class, Interface, Struct, Enum.
- Function, Method, Property, Field.
- API endpoint, Test, Package or dependency.

Each entity should have a stable identity within a repository and a version-aware identity across revisions.

### 7.5 Code relationships

Examples:

- Defines
- Contains
- Calls
- References
- Implements
- Inherits
- Depends on
- Imports
- Exposes
- Tests
- Overrides

Not all relationships can be resolved perfectly. Store relationship type, extraction method, evidence, and confidence where relevant.

### 7.6 AI-assisted code understanding

Use AI to enrich deterministic analysis with higher-level interpretations:

- Likely responsibility of a class or module.
- Business concepts represented by code.
- Architectural role.
- Workflow or process summaries.
- Potential domain boundaries.
- Explanations of complex code paths.

Store these as interpretations with model and prompt metadata, generation time, evidence references, and confidence or review status. Do not overwrite deterministic facts with generated text.

## 8. Jira and Document Understanding

### 8.1 Jira knowledge

Normalize Jira information into common entities:

- Project
- Issue
- Epic
- Story
- Task
- Bug
- Acceptance criterion
- Comment
- Issue relationship

Preserve original identifiers and source URLs.

### 8.2 Document knowledge

For each document:

1. Extract text and metadata.
2. Preserve document identity and version.
3. Split content into meaningful sections.
4. Extract headings, references, tables, and important entities where possible.
5. Generate embeddings for retrieval.
6. Identify links to repositories, modules, APIs, Jira issues, and domain concepts.
7. Preserve page, section, or heading references.

### 8.3 Linking requirements to implementation

Requirement-to-code mapping is valuable but difficult. Use several signals:

- Explicit Jira keys in commits, PRs, branches, or comments.
- Links in documentation.
- References in source comments.
- Shared identifiers and domain terms.
- Semantic similarity.
- AI-assisted candidate relationship analysis.

Represent links with provenance type, evidence, and confidence. Semantic similarity alone is not proof that a requirement is implemented by a particular method.

## 9. Canonical Knowledge Model

The platform should define a canonical model independent of individual source systems.

### 9.1 Main entity groups

| Group | Example entities |
|---|---|
| Workspace | Organization, Workspace |
| Repository | Repository, Branch, Commit |
| Code | Project, File, Symbol, API, Test |
| Work management | Jira Project, Issue, Acceptance Criterion |
| Documentation | Document, Section, Decision Record |
| Delivery | Pull Request, Change Set |
| Analysis | Analysis Run, Summary, Finding |
| Knowledge | Entity, Relationship, Evidence, Knowledge Version |

### 9.2 Relationship model

A relationship should record:

- Source entity
- Target entity
- Relationship type
- Origin: deterministic extraction, source-system link, or AI inference
- Evidence references
- Confidence or verification status
- Validity or knowledge version
- Creation and update timestamps

### 9.3 Provenance

Every knowledge item should be traceable to one or more source records.

Examples:

- `repo://payments/src/PaymentService.cs`
- Symbol identity and line range at a particular commit.
- Jira issue key and source URL.
- Document ID, version, page, or heading.
- Pull request and commit identifiers.

Line numbers can change between revisions. Use commit-aware source references and re-resolve line ranges when updating knowledge.

## 10. Storage Strategy

Avoid selecting multiple specialized databases before the workload is understood. Start with a storage design that supports required access patterns and can evolve.

### 10.1 Logical storage needs

| Storage capability | Purpose |
|---|---|
| Relational metadata | Workspaces, repositories, sources, jobs, entities, versions |
| Relationship storage | Code dependencies and cross-source links |
| Vector search | Semantic retrieval over code and document chunks |
| Full-text search | Exact identifiers, symbols, Jira keys, and text |
| Artifact storage | Raw content, extracted content, analysis outputs |

### 10.2 Initial implementation option

A pragmatic starting point:

- PostgreSQL for relational data.
- pgvector for embeddings.
- PostgreSQL full-text search for initial lexical retrieval.
- Relational edge tables for the first relationship model.
- File or object storage for raw and derived artifacts.

This avoids introducing operational complexity too early. Evaluate a dedicated graph or search engine only when actual query volume, graph traversal patterns, or search requirements justify it.

### 10.3 Multi-repository isolation

Every source and knowledge record should belong to a workspace and, where applicable, a repository or project.

The model should support:

- Repository-specific retrieval.
- Workspace-wide retrieval.
- Explicit cross-repository links.
- Access control at workspace, source, and repository levels.
- Independent indexing and synchronization status.

## 11. Knowledge Retrieval and Context Building

Retrieval should combine multiple strategies rather than rely on vector similarity alone.

### 11.1 Hybrid retrieval

A typical request may combine:

1. Exact identifier search.
2. Full-text search.
3. Semantic vector search.
4. Relationship traversal.
5. Metadata and scope filters.
6. Ranking and evidence selection.

Searching for `PaymentService.CalculateFee` should prioritize exact symbol matches. A question such as "where is late payment pricing handled?" may need semantic search and graph traversal.

### 11.2 Context builder

The context builder turns retrieved knowledge into a bounded, useful package for an AI agent.

Responsibilities:

- Understand the request and scope.
- Retrieve relevant issues, symbols, documents, and relationships.
- Rank and deduplicate evidence.
- Respect repository and workspace boundaries.
- Enforce token or payload budgets.
- Include source references and knowledge versions.
- Separate facts from inferred explanations.
- Return structured output that an agent can consume.

The context builder should report gaps and uncertainty rather than invent missing information.

### 11.3 Prebuilt knowledge and on-demand analysis

Use a hybrid approach.

**Prebuilt knowledge**
- Repository structure and symbols.
- Dependency relationships.
- Document chunks and embeddings.
- Jira metadata and explicit links.
- Stable architecture and module summaries.

**On-demand analysis**
- Deep explanation of a complex code path.
- Candidate mapping between a new requirement and code.
- Focused impact analysis.
- Investigation of conflicting or incomplete evidence.

On-demand analysis should be bounded, observable, and optionally persisted as a proposed knowledge enrichment. It should not automatically convert every generated answer into trusted knowledge.

## 12. Continuous Knowledge Updates

The platform should maintain a lifecycle for knowledge freshness.

```mermaid
flowchart TD
    A["Source change detected"] --> B["Create ingestion job"]
    B --> C["Fetch changed content"]
    C --> D["Normalize and compare versions"]
    D --> E["Identify affected entities"]
    E --> F["Re-run relevant analyzers"]
    F --> G["Update relationships and indexes"]
    G --> H["Refresh derived summaries"]
    H --> I["Publish knowledge version"]
    I --> J["Expose updated knowledge"]
```

### 12.1 Incremental update examples

**Code change**
- Compare commits.
- Identify changed files.
- Re-parse affected files.
- Re-resolve impacted symbols and relationships.
- Refresh affected summaries and embeddings.

**Jira change**
- Detect issue updates.
- Refresh issue fields and comments in scope.
- Re-evaluate relationships to code and documents where necessary.

**Document change**
- Detect a new version or changed content hash.
- Re-extract changed sections.
- Refresh embeddings and candidate relationships.

### 12.2 Consistency and recovery

Processing should be idempotent. A job may be retried without creating duplicate entities or relationships.

Track:

- Source checkpoint.
- Job state.
- Input version or hash.
- Processing version.
- Analyzer version.
- Output version.
- Errors and retry count.

A failed update should not leave the knowledge store in an ambiguous partially updated state. Use transactions or staged publication where appropriate.

## 13. MCP Interface for AI Agents

MCP is the primary agent-facing integration in the initial product.

The MCP server should expose small, focused tools with clear input schemas and predictable, structured responses. Tool descriptions should explain when a tool is useful and what scope it searches.

### 13.1 Candidate MCP tools

| Tool | Purpose |
|---|---|
| `list_repositories` | List repositories available to the caller |
| `search_code` | Search code using exact, lexical, and semantic strategies |
| `get_symbol` | Retrieve a symbol and its source evidence |
| `get_dependencies` | Retrieve direct or bounded transitive dependencies |
| `get_architecture` | Retrieve repository or module architecture knowledge |
| `search_requirements` | Search Jira issues and acceptance criteria |
| `get_issue_context` | Retrieve a Jira issue with related engineering knowledge |
| `get_related_issues` | Find related Jira work items |
| `search_documentation` | Search technical documents |
| `get_document_section` | Retrieve a document section with source references |
| `analyze_impact` | Produce an evidence-backed change impact analysis |
| `explain_business_logic` | Explain a business concept or code path |
| `get_knowledge_context` | Build a bounded context package for a task |

This is a candidate tool set, not a requirement to implement every tool immediately.

### 13.2 Example agent interaction

An AI coding agent receives Jira issue `PAY-123`.

```text
1. get_issue_context("PAY-123")
2. search_requirements("PAY-123")
3. get_knowledge_context("PAY-123")
4. get_dependencies("PaymentService.CalculateFee")
5. search_documentation("payment calculation rules")
```

The agent receives relevant code, requirements, documentation, relationships, and evidence without independently crawling every source.

### 13.3 MCP response design

Responses should include structured fields such as:

- Result summary.
- Matched entities.
- Relationships.
- Source references.
- Repository and commit scope.
- Knowledge version.
- Evidence type.
- Confidence or verification status where relevant.
- Warnings, missing information, or truncation details.

Do not return huge source dumps by default. Provide focused results and allow agents to request additional detail.

### 13.4 Security

MCP requests must respect caller authorization. The platform must not expose a repository, Jira project, or document merely because it has been indexed.

Apply authorization before retrieval and before returning evidence. Avoid leaking restricted names, snippets, or metadata through search results.

## 14. AI Responsibilities and Model Integration

Use LLMs selectively for tasks where they add value:

- Summarization.
- Business concept extraction.
- Architecture interpretation.
- Requirement-to-code candidate mapping.
- Document classification.
- Complex code explanation.
- Ambiguity resolution.
- On-demand investigation.

Use deterministic components for:

- Syntax and symbol extraction.
- Resolvable references and calls.
- Git change detection.
- Jira source synchronization.
- File and document identity.
- Exact identifiers.
- Access control.
- Version tracking.

### 14.1 Structured AI outputs

AI enrichment should use validated schemas. Example:

```json
{
  "entity_id": "symbol:payments:PaymentService",
  "summary": "Coordinates payment fee calculation and payment processing.",
  "responsibilities": [
    "Coordinates fee calculation",
    "Delegates policy decisions"
  ],
  "related_concepts": [
    "Payment",
    "Fee Policy"
  ],
  "evidence": [
    {
      "source_id": "repo:payments",
      "commit": "abc123",
      "path": "src/PaymentService.cs"
    }
  ],
  "status": "proposed"
}
```

Treat the output as a proposed interpretation until validated or reviewed according to policy.

### 14.2 Evaluation

Measure platform quality, not just whether an LLM returns a response.

Useful evaluation dimensions:

- Retrieval relevance.
- Evidence correctness.
- Symbol resolution accuracy.
- Requirement-to-code mapping precision.
- Impact analysis coverage.
- Freshness after source changes.
- Unsupported claim rate.
- Context size and latency.
- Cost per successful query.

Build a repeatable evaluation dataset from real repositories and engineering questions.

## 15. Suggested .NET Technology Direction

The platform can be implemented primarily with .NET while using language-specific tooling where appropriate.

| Area | Initial technology direction |
|---|---|
| Backend API | ASP.NET Core |
| Background processing | .NET Worker Services |
| C# analysis | Roslyn and MSBuild Workspace |
| TypeScript analysis | TypeScript Compiler API through a dedicated analyzer process or service |
| Persistence | PostgreSQL |
| Vector search | pgvector |
| Initial lexical search | PostgreSQL full-text search |
| MCP | A compatible .NET MCP SDK |
| AI integration | Provider-neutral LLM and embedding abstractions |
| UI | React and TypeScript |
| Artifact storage | Local filesystem initially; object storage when needed |

Technology choices should be validated against required SDK versions, supported language features, and deployment environment before implementation.

Keep the TypeScript analyzer isolated behind a stable contract. The overall platform can remain .NET without forcing every language-analysis tool to be implemented in C#.

## 16. Logical Component and Project Structure

A possible modular-monolith structure:

```text
src/
  CodebaseIntelligence.Api/
  CodebaseIntelligence.Application/
  CodebaseIntelligence.Domain/
  CodebaseIntelligence.Infrastructure/

  CodebaseIntelligence.Ingestion/
  CodebaseIntelligence.Connectors.Git/
  CodebaseIntelligence.Connectors.Jira/
  CodebaseIntelligence.Connectors.GitHub/
  CodebaseIntelligence.Connectors.Documents/

  CodebaseIntelligence.Analysis.Abstractions/
  CodebaseIntelligence.Analysis.DotNet/
  CodebaseIntelligence.Analysis.TypeScript/

  CodebaseIntelligence.Knowledge/
  CodebaseIntelligence.Retrieval/
  CodebaseIntelligence.Context/
  CodebaseIntelligence.AI/

  CodebaseIntelligence.Mcp/
  CodebaseIntelligence.Worker/

tests/
  CodebaseIntelligence.UnitTests/
  CodebaseIntelligence.IntegrationTests/
  CodebaseIntelligence.EvaluationTests/

tools/
  typescript-analyzer/
```

The exact project boundaries can change as implementation becomes clearer. Keep domain contracts independent of connector and provider implementations.

### 16.1 Important boundaries

- Connectors know how to communicate with external systems.
- Language analyzers know how to analyze a programming language.
- The knowledge model knows canonical entities and relationships.
- Retrieval knows how to find and rank knowledge.
- Context building knows how to prepare bounded agent context.
- MCP knows how to expose capabilities to agents.
- Background workers coordinate asynchronous processing.

Avoid putting business logic into controllers, MCP tool handlers, or connector implementations.

## 17. Multi-Tenancy, Permissions, and Security

Even for an initially local deployment, design the data model with clear workspace and repository ownership.

Important requirements:

- Workspace and repository-level access boundaries.
- Source-system credentials stored securely.
- Least-privilege connector permissions.
- Secret redaction before embedding or sending content to external models.
- Configurable exclusion rules for files and directories.
- Respect for ignored files and repository access restrictions.
- Audit records for ingestion and knowledge access.
- Authorization checks in MCP and API paths.
- Retention and deletion policies for synchronized source data.

Do not assume that an indexed item is safe to expose to every agent or user.

## 18. Observability and Operations

The platform should make ingestion and retrieval behavior inspectable.

**Ingestion metrics**
- Number of sources and repositories.
- Files and documents processed.
- Processing duration.
- Queue depth and job failures.
- Incremental update size.
- Last successful synchronization.
- Analyzer and embedding versions.

**Knowledge quality metrics**
- Entity and relationship counts.
- Unresolved references.
- Stale knowledge percentage.
- AI enrichment success and review rates.
- Provenance coverage.
- Retrieval relevance and evaluation scores.

**MCP metrics**
- Tool invocation count.
- Latency by tool.
- Result count and payload size.
- Authorization denials.
- Errors and timeouts.
- Context assembly cost and token estimates where available.

Each processing job should have a traceable ID and retain enough metadata to reproduce or investigate its output.

## 19. Implementation Roadmap

Build the system in vertical slices. Each phase should deliver a usable capability.

### Phase 1 — Repository Knowledge Foundation

**Goal:** Build reliable structured knowledge from one or more code repositories.

- Workspace and repository management.
- Git connector.
- Initial C# and TypeScript analyzers.
- File and symbol indexing.
- Basic dependency relationships.
- PostgreSQL metadata and relationship storage.
- Exact and full-text search.
- Initial knowledge query API.

**Exit criteria:** A user can index multiple repositories and query files, symbols, and basic dependencies with source evidence.

### Phase 2 — Semantic Knowledge and Retrieval

**Goal:** Make repository knowledge searchable by meaning.

- Chunking strategy for code and documents.
- Embeddings and vector retrieval.
- Hybrid retrieval and ranking.
- Module and repository summaries.
- Context builder with source references.
- Retrieval evaluation dataset.

**Exit criteria:** A developer can ask natural-language questions and receive relevant code context with traceable evidence.

### Phase 3 — Jira and Document Integration

**Goal:** Connect engineering requirements and documentation to code knowledge.

- Jira connector.
- Document connectors and parsers.
- Issue and document entities.
- Candidate requirement-to-code relationships.
- Cross-source search.
- Issue context assembly.

**Exit criteria:** The platform can prepare a useful, evidence-backed knowledge package for a Jira task.

### Phase 4 — MCP Agent Integration

**Goal:** Make the platform useful to external AI coding agents.

- MCP server.
- Focused tools for code, issues, dependencies, documents, and context.
- Structured tool response schemas.
- Authorization and audit.
- Integration tests with supported AI clients.

**Exit criteria:** An external agent can retrieve task-specific engineering knowledge through MCP.

### Phase 5 — Continuous Knowledge Updates

**Goal:** Keep knowledge synchronized with source changes.

- Git and GitHub change detection.
- Jira update synchronization.
- Document version detection.
- Incremental re-analysis.
- Knowledge versioning.
- Job recovery and idempotency.

**Exit criteria:** Changes to source systems update only affected knowledge and are visible to MCP consumers.

### Phase 6 — Advanced Intelligence

**Goal:** Improve the platform from a retrieval system into an engineering intelligence system.

- Impact analysis.
- Business logic explanation.
- Architecture relationship discovery.
- Cross-repository analysis.
- On-demand deep analysis.
- Knowledge enrichment review and validation.
- Automated quality evaluation.

**Exit criteria:** The platform can answer complex engineering questions with measurable quality and clear evidence.

## 20. Recommended First Vertical Slice

Do not start by implementing every connector, every language, and every MCP tool.

Build this end-to-end slice first:

1. Register one workspace and two repositories.
2. Index C# and TypeScript source files.
3. Extract files, projects, symbols, and resolvable relationships.
4. Persist the entities and relationships.
5. Implement exact symbol search and dependency lookup.
6. Expose `search_code`, `get_symbol`, and `get_dependencies` through an API.
7. Add an MCP server that exposes those same capabilities.
8. Connect one AI coding agent and test real questions against the repositories.

This validates the most important architectural assumption: a reusable knowledge engine can serve an external agent without embedding domain logic in the MCP layer.

After that, add Jira and documents to the same canonical knowledge model.

## 21. Key Risks and Design Questions

| Risk or question | Recommended direction |
|---|---|
| LLM-generated facts may be wrong | Preserve provenance, distinguish facts from interpretations, evaluate outputs |
| Requirement-to-code links may be ambiguous | Store candidate links with evidence and confidence |
| Large repositories may be expensive to analyze | Incremental processing, bounded concurrency, caching |
| Embeddings may miss exact identifiers | Combine vector, lexical, and exact search |
| Graph queries may become expensive | Bound traversal depth and measure real workloads |
| Source data may be sensitive | Enforce permissions, redaction, and source-specific access |
| Knowledge may become stale | Track source checkpoints and publish versioned updates |
| Too many infrastructure components too early | Start with a modular monolith and PostgreSQL |
| MCP tools may return too much context | Use focused tools, limits, pagination, and context budgets |
| Multiple repositories may share concepts | Support workspace scope and explicit cross-repository relationships |

Open design questions to resolve during implementation:

- Should the first deployment be local, team-hosted, or cloud-hosted?
- Which Jira and GitHub authentication modes are required?
- What repository sizes and languages must be supported initially?
- Which source types must be excluded from indexing?
- What are the expected freshness and retrieval latency targets?
- Should AI-generated knowledge require human approval before becoming reusable knowledge?

## 22. Final Architecture Direction

The Codebase Intelligence Platform should be built as a **knowledge system for software engineering**, not as a chatbot and not as a thin wrapper around vector search.

Its differentiating capabilities are:

1. Language-aware, deterministic code analysis.
2. A canonical knowledge model connecting code, requirements, documents, and delivery history.
3. Hybrid retrieval combining exact search, semantic search, and relationship traversal.
4. Incremental knowledge updates with versioning and provenance.
5. Evidence-backed context assembly for AI agents.
6. A secure MCP interface that exposes knowledge without coupling agents to internal storage.

The recommended starting point is a .NET modular monolith, PostgreSQL-based storage, dedicated language analyzers, and an MCP access layer. Begin with repository intelligence, validate the knowledge model, then add Jira and documents, continuous updates, and advanced analysis.

> An AI agent should be able to understand a software system by querying its engineering knowledge layer, instead of repeatedly rediscovering that system from raw code, tickets, and documents.
