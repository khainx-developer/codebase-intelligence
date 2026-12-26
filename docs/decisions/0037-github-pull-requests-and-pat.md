# 0037 GitHub pull requests with a per-source personal access token

Status: Accepted (M5 GitHub connector). Reuses the secret store from [ADR 0035](0035-per-source-jira-credentials.md).

## Context

M5 needs pull request and commit context from GitHub. The platform is read-only toward external systems, and the token must never reach the database, logs or responses.

## Decision

- **GitHub source.** One per platform repository: `github_sources` holds `Owner`, `Name`, `Enabled` and timestamps under a random `GitHubSourceId`, with a unique index on `(WorkspaceId, RepositoryId)`. The owner and name cannot be changed to point at another platform repository.
- **Token.** A personal access token stored in the ADR 0035 secret store under `github-source/<id>`. On create the secret is written first, then the row (removed again if the row fails). On update, an empty token keeps the stored one. Delete removes the row, then the secret. API responses carry only `tokenSet`. `GitHubConnection.ToString` redacts the token. The token is not passed to git.
- **GET only.** The client sends `GET /repos/{owner}/{name}/pulls?state=all&sort=updated&direction=asc&per_page=100&page=N` and `GET /pulls/{n}/commits`, with a bearer header. No other verb is ever used.
- **Pull requests.** `pull_requests` has id `LinkSourceIds.ForPullRequest(repository, number)`, unique `(RepositoryId, Number)`, `Origin = SourceSystem`, and reference `#123`. Upsert is find-then-update in one transaction.
- **PR commit lists only.** `pull_request_commits` links a PR to a commit SHA. `GitCommitId` is set only when change detection already stored that commit; the connector never creates commit rows, so there is no second commit record. There is no repository-wide commit stream.
- **Paging and cursor.** Pull requests are paged ascending by update time (`sort=updated&direction=asc`), always from page 1, because the pulls endpoint has no `since`. `github_sync_checkpoints` holds a per-repository `UpdatedAtCursor` (null = never synced) that moves in the same transaction as the pull requests and never moves backward. Each run drops pull requests older than the cursor minus an overlap window (default 5 minutes) client-side and re-fetches the rest; upserts are idempotent, so the overlap is safe and catches updates that share the cursor's timestamp. Invariant: every pull request with `updated_at <= UpdatedAtCursor` is stored.
- **Caps and completion.** A page cap or a pull request cap ends a run early and marks it `Capped` (returned and logged, not stored). A capped run moves the cursor only to the last pull request it stored, so the next run continues from there. The client decides "complete" only from GitHub's signal (an empty page, or no `rel="next"` link), never from a short page, because a cap can cut a page short.
- **Why newest-first was rejected.** With `direction=desc`, a capped run fetches the newest pull requests and leaves older ones unfetched. Moving the checkpoint to the newest fetched update skips those older pull requests for good, and keeping the old checkpoint never progresses past the newest N. Ascending order with a cursor loses nothing: everything unfetched is newer than the cursor.
- **Limits** (options): 10 pages of 100 pull requests per run, 500 pull requests per run, 250 commits per pull request, bodies truncated at 8,000 characters.
- **Errors.** 401, 403 and 429 throw an exception whose message is `GitHub returned <status>` with no body or token. The run fails and the checkpoint stays. `Retry-After` is not read; the next cycle retries.
- **Worker.** Runs on the same global interval, skips sources with no token, and isolates each source with its own scope and try/catch, logging the source id and exception type only.

## Consequences

- The secret store is Windows-only (ADR 0035), so GitHub sync does not run on other hosts. Change detection still does.
- Commits older than the change-detection baseline appear in PR links with no `GitCommitId`.
- Private repositories are fetched by git however the mirror already is; the token serves the GitHub API only.
- Pages of pull requests the cursor has already passed do not count against `MaxPages`. A page is free when it has no pull request with `updated_at` above the cursor (a page whose newest item is the cursor pull request, or sits in the overlap window, is free; its overlap items are still re-stored). The client keeps requesting pages until it reaches pull requests newer than the cursor, GitHub signals no more pages, or the pull request cap is hit, so `MaxPages` bounds only the pages that contribute new pull requests. With no cursor every page counts.
- Request cost per run grows with repository size, because every run re-reads from page 1 (the pulls endpoint has no `since`). This buys correctness (no pull request is lost and the sync always progresses) with more requests. GitHub's primary and secondary rate limits are the real bound, not `MaxPages`. A 403 or 429 fails the run and keeps the cursor. A stored page-offset hint was considered and rejected as extra state that can go stale.
- The migration adds tables; a follow-up migration renames the checkpoint column to `UpdatedAtCursor`, makes it nullable and clears old values, so the first run after it re-syncs from the beginning.
