# Repo Management App: Requirements

As of 2026-12-20. Written for: the engineers building the UI and the operator who runs the platform.

## Goals and context

The platform today is driven through the REST API and the MCP server. Registering a repository, starting ingestion and managing API keys need hand-built HTTP calls. This app gives the workspace owner a browser UI for those tasks, plus a read-only explorer for the extracted knowledge.

The architecture doc names React and TypeScript for the UI. `docs/plan.md` lists the knowledge explorer as an unchecked item after M2. This work starts it, and the requirements below cover the full explorer.

## Users and scope

The primary user is the platform operator who creates workspaces, registers repositories and starts ingestion. A developer uses the explorer to look up symbols, files and architecture.

Scope is the full explorer, with repository management first.

| Area | In scope for this work | Out of scope |
| --- | --- | --- |
| Admin | Create a workspace, view a workspace | User accounts and login |
| Repositories | Register a local path or git URL, list repositories, show last indexed commit | Editing or deleting a registration |
| Ingestion | Enqueue a commit SHA, show job status and phase, poll until done | Scheduling, webhooks, incremental updates (M5) |
| API keys | Create, list and revoke workspace keys | OIDC login (ADR 0002, later) |
| Explorer | Symbol search, file search, symbol detail, dependencies, architecture, knowledge context | Impact analysis and business logic explanations (M6) |
| Sources | Nothing in v1 | Jira and document source setup from the UI |

## Functional requirements

Each requirement has an ID so it can be referenced in reviews and tests. Requirements marked (new endpoint) depend on the backend gaps below.

### Workspaces and repositories

- FR-1: Create a workspace with a name, using the admin key. Show the new workspace ID.
- FR-2: Show a workspace by ID.
- FR-3: Register a repository with a name, a location (absolute local path, or http, https or git URL) and a default branch. Show the API's error text when registration is refused.
- FR-4: List the repositories in a workspace, sorted by name, with last indexed commit (new endpoint).
- FR-5: Show one repository: location, default branch, last indexed commit and creation time.

### Ingestion

- FR-6: Start ingestion for a repository at a full commit SHA entered by the user. An empty value means the latest commit of the default branch, resolved by the Worker.
- FR-7: Show a job's status, phase, attempt count, next attempt time and error. Poll until the status is terminal.
- FR-8: List ingestion jobs for a repository, newest first (new endpoint).

### API keys

- FR-9: Create a workspace API key with a name and optional expiry. Show the secret once, with a copy action and a warning that it cannot be shown again.
- FR-10: List keys with name, prefix, creation time, expiry and revoked state. Never show a secret after creation.
- FR-11: Revoke a key after the user confirms.

### Explorer

- FR-12: Search symbols by text, filtered by repository, kind and language. Page with the cursor and show truncation warnings.
- FR-13: Find files by path text, filtered by repository and language.
- FR-14: Show symbol detail: qualified name, kind, signature, accessibility, evidence (repository, path, line range, commit) and origin.
- FR-15: Show a symbol's dependencies to a depth of 1 to 3, paginated.
- FR-16: Show the architecture as modules and edges, for one repository or the whole workspace, with gaps and warnings.
- FR-17: Answer a knowledge context question within a token budget. Show facts, inferred items, gaps and warnings separately.

## Auth and security

The API uses two key kinds (ADR 0017). The admin key comes from `Auth:AdminKeyHash` on the server. Workspace keys are created by the admin and work for one workspace only.

- SEC-1: Admin actions (create workspace, create, list and revoke keys) need the admin secret. Workspace actions need a workspace key.
- SEC-2 (proposed): The admin secret is entered per session and is not stored.
- SEC-3 (proposed): Keys are kept in `sessionStorage`, so they clear when the tab closes. They are not kept in `localStorage`.
- SEC-4: The only place a secret is shown is the one-time display after a key is created.
- SEC-5: A 401 means the key is missing, invalid, revoked or expired. A 404 on a workspace route means the workspace is unknown or the key belongs to another workspace. The UI shows these as different messages.
- SEC-6: The UI never sends keys to any host other than the API. Requests go through the same-origin `/api` path.

## Backend API gaps to close

Checked against the code on 2026-12-20. The UI cannot meet FR-4 and FR-8 until these are added.

- GAP-1: `GET /workspaces/{workspaceId}/repositories` is missing. `IRepositoryService.ListAsync` already exists and is wired in `RepositoryService`, so this is a routing change in `RegistrationEndpoints`. Results are capped, and the cap comes with a truncation warning.
- GAP-2: No endpoint lists ingestion jobs for a repository. `IIngestionService` has only enqueue and get-by-ID, so this needs a new service method and query.
- GAP-3: No endpoint lists workspaces. Creating a workspace returns its ID, and the user stores that ID. This is acceptable for v1, and a list is a later change.
- GAP-4: The Worker must run for any ingestion job to finish. The UI shows jobs as queued until it does.

The UI calls the API through a development proxy, so no CORS change is needed (SEC-6).

## Non-functional requirements

- NFR-1 (proposed): The app runs in the current stable Chrome, Edge and Firefox.
- NFR-2: The app is React with TypeScript, built with Vite, in `tools/web`. It follows the Node tool setup used in `tools/typescript-analyzer`: Node 22 or later and `npm ci`.
- NFR-3: No list request asks for more than 200 items, which is the API maximum (`PageLimits.Max`). Lists page with a cursor.
- NFR-4: Job status polls every 5 seconds, which matches the Worker's poll interval, and stops at a terminal state.
- NFR-5 (proposed): Vitest covers the API client and the state logic. A manual run against a live API covers each FR once before release.
- NFR-6 (proposed): Form fields have labels, and every action works with the keyboard.
- NFR-7: The app contains no secrets and no real repository paths in source files.

## Acceptance criteria

- AC-1 (FR-1, FR-2): Creating a workspace with the admin secret returns an ID, and viewing that ID shows the same name.
- AC-2 (FR-3, FR-4, FR-5): A registered repository appears in the list with its default branch and last indexed commit, and its detail page shows its location.
- AC-3 (FR-6, FR-7): Starting ingestion for a commit returns a job, and the status moves to a terminal state without a page reload.
- AC-4 (FR-8): After two ingestion runs, the job list shows both, newest first.
- AC-5 (FR-9, FR-10, FR-11): A created key's secret appears once. It is absent from the key list, and a revoked key is marked revoked and stops authenticating.
- AC-6 (SEC-5): A revoked key shows the 401 message, and a key from another workspace shows the 404 message.
- AC-7 (FR-12 to FR-17): Each explorer view returns results for a repository that has been ingested, and truncation warnings from the API are visible on screen.

## Open questions

1. Is entering the admin secret per session acceptable for v1, or does the operator want a separate admin screen behind a deployment-level login?
2. Should Jira and document sources be configurable from the UI in a later phase, or stay in configuration files?
3. Will the UI be served by the API in production, or by a separate static host? The dev proxy assumes the second for development only.
4. Is a workspace list needed in v1 (GAP-3), or is storing the workspace ID enough?
