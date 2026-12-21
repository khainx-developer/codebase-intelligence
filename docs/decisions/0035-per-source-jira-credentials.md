# 0035 Per-source Jira credentials with a local encrypted secret store

Status: Accepted (M4 Jira sources). Amends [ADR 0024](0024-jira-cloud-api-token-auth.md) for where configuration and tokens come from.

## Context

ADR 0024 supported one Jira Cloud site and one API token per process, read from `Jira__ApiToken` or user secrets. Several projects, and projects on more than one site, could not be configured that way. The owner wants to enter each project's token from the UI, and the platform runs locally, so the token store is a local encrypted file rather than a cloud secret manager.

## Decision

- **Jira source.** A source is one Jira site, one account email and one project key, owned by a workspace. It holds `SiteUrl`, `Email`, `ProjectKey`, `AcceptanceCriteriaFieldId` (per site, optional), `Enabled` and timestamps. Its ID is a random `JiraSourceId`, stored in `jira_sources`.
- **One source per project key per workspace.** A unique index on `(WorkspaceId, ProjectKey)` enforces it, and the project key cannot change on update. Issue IDs and the checkpoint are keyed by workspace and project key, so two sites with the same project key in one workspace would overwrite each other's issues. Supporting that needs an identity change that is out of scope here and is deferred.
- **Checkpoint.** Unchanged: `(WorkspaceId, ProjectKey)`, written in the same transaction as the issues.
- **Secret store.** Each token is stored under the name `jira-source/<sourceId>` in `secrets.json` under `Secrets:RootPath` (default `./data/secrets`, git-ignored). Each value is protected with Windows DPAPI for the current user (`ProtectedData`, `DataProtectionScope.CurrentUser`). The file is written to a temp file and moved over the old one. The process holds an in-process lock; the API and the Worker are separate processes and only the API writes secrets, so no cross-process lock is taken.
- **Non-Windows hosts.** `DpapiSecretStore` is Windows-only. On other hosts the app still starts, and `UnavailableSecretStore` fails Jira secret operations with a clear message. Jira sync therefore does not run there.
- **Database.** Stores the source row only, never a token.
- **API.** Admin only (SEC-1): `GET|POST /workspaces/{id}/jira-sources` and `PUT|DELETE /workspaces/{id}/jira-sources/{sourceId}`. The request accepts `apiToken` on create, and on update an empty or missing token keeps the stored one. Responses carry `tokenSet` and never the token.
- **Create order.** The secret is written before the row, so a stored row never lacks its token. If the row fails to save, the secret is removed again. Delete removes the row first, then the secret: a leftover secret is harmless, a row with no secret would sync with nothing.
- **Worker.** Each cycle (every 15 minutes) syncs every enabled source in every workspace, reading its token from the store. A source with no token is logged and skipped. A failure is logged with the source ID and project key only.
- **Configuration.** The global `Jira` section is removed. `JiraOptions` and its validator are gone; the connector takes an explicit `JiraConnection` (site, email, token) per call. `JiraConnection.ToString` redacts the token.
- **UI.** A "Jira sources" tab in the workspace page (admin session). The token field is write-only and cleared after save; the list shows "Stored" or "Not set".

## Consequences

- Tokens are tied to the Windows user account. Anyone running code as that user can decrypt the file, so DPAPI protects against other users and against copying the file, not against the owner's own account. Moving the platform to another machine or user means re-entering the tokens.
- Editing a token takes effect on the next Worker cycle, with no restart.
- The `AddJiraSources` migration adds the `jira_sources` table only. No existing table changes.
- The UI and the API record only whether a token exists. Tokens are not written to logs, error messages or evidence.
- Two sites with the same project key in one workspace are not supported yet (see above).
- ADR 0024's rules still hold: no token in `appsettings*.json`, in the database, in logs or in evidence. The token source is now the secret store, and `Jira__ApiToken` is no longer read.
