# 0024 Jira Cloud API token authentication

Status: Accepted (M4 slice 1). Token source and configuration are superseded by [ADR 0035](0035-per-source-jira-credentials.md).

## Context

M4 adds a Jira connector. The architecture document leaves the Jira auth mode open (section 21). The project owner chose Jira Cloud with an API token.

## Decision

- **Auth:** Jira Cloud API token. Each request sends `Authorization: Basic base64(email:apiToken)`. Jira Server, Data Center and OAuth 2.0 (3LO) are out of scope.
- **Token source (superseded by ADR 0035):** the token was read only from configuration that the host supplies from an environment variable (`Jira__ApiToken`) or user secrets. It is never in `appsettings*.json`, the database, a log line, an exception message or an evidence field. Error messages carry the HTTP status code only, never a response body or request header.
- **No new NuGet package.** The connector uses `HttpClient`. `Microsoft.Extensions.Http` and the resilience packages are not referenced.
- **Client lifetime:** one long-lived `HttpClient` on a `SocketsHttpHandler` with `PooledConnectionLifetime` set, so connections are reused and DNS changes are still picked up.
- **Retry policy:** written by hand in the connector. HTTP 429 and 5xx are retried up to 3 attempts in total. The delay is `Retry-After` when present, otherwise exponential (1 s, 2 s), and is capped at 60 s. HTTP 401 and 403 are never retried and fail the run with a clear error. Other 4xx fail the run immediately.
- **API:** Jira Cloud REST v3 (`/rest/api/3/search/jql` with `nextPageToken` paging, and `/issue/{key}/comment` when the search result holds fewer comments than the total). Bodies are ADF and are converted to plain text; the raw ADF is not stored.
- **Configuration (superseded by ADR 0035):** the global `Jira` section with `SiteUrl` (absolute https), `Email`, `ProjectKeys`, `AcceptanceCriteriaFieldId` (it differs per site), `WorkspaceId` and `Enabled`. The options are validated with `ValidateOnStart` when `Enabled` is true. There is no Jira source registration endpoint; the workspace holds a list of project keys and one run covers one project.
- **Checkpoint:** one row per `(WorkspaceId, ProjectKey)` holds the largest Jira `updated` seen. The first run is a full fetch. Later runs filter on `updated >= "<checkpoint minus 5 minutes>"`. The JQL date has minute precision and is written in UTC, so the window absorbs rounding; the site timezone is assumed to be UTC, and a different timezone can shift the window by its offset. The checkpoint is written in the same transaction as the issues, so a failed run leaves it unchanged.
- **Provenance:** `Origin.SourceSystem` marks deterministic facts from non-Git sources. Issues and criteria carry the Jira key, the source URL (`<site>/browse/<KEY>`) and the fetched version (Jira `updated`). `SourceEvidence` has no path field, so relationship evidence carries `jira:<KEY>@<updated>` in `CommitSha` (64 characters, so keys are limited to 38). Jira edges (`EpicOf`, `ParentOf`, `LinksTo`) run from the issue that holds the reference to the referenced issue, with `RepositoryId = null`.
- Non-Git connectors do not use `knowledge_versions` or `ingestion_jobs`; both are repository- and commit-scoped.

## Consequences

- Credentials are tied to one Atlassian user; rotating the token needs a host restart.
- Edges can point at issues that are not ingested yet; there is deliberately no foreign key on edge targets.
- The migration only adds tables; the new enum values are stored as text.
