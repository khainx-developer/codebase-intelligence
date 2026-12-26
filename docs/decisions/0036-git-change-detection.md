# 0036 Git change detection by polling

Status: Accepted (M5 change detection). Amends the canonical model: commits get entity rows. Builds on [ADR 0035](0035-per-source-jira-credentials.md) only for the worker pattern.

## Context

Until now the platform learned about new commits only when someone queued an index job. M5 needs to notice new commits by itself. Commits, branches and pull requests had no entity row; their ids came from `LinkSourceIds`. Counting and linking commits needs rows.

## Decision

- **Polling.** A worker runs every `ChangeDetection:PollInterval` (global, must be greater than zero, default 5 minutes, `ValidateOnStart`). Each cycle lists every repository in every workspace, with a fresh scope and a try/catch per repository. A failure is logged with the repository id only. No webhooks.
- **Detection.** The service ensures the mirror (which fetches), resolves the head of `Repository.DefaultBranch`, and lists the commits between the checkpoint (exclusive) and the head with `git log --reverse --name-status -M`.
- **Checkpoint.** `git_change_checkpoints`, keyed by `(WorkspaceId, RepositoryId)`, holds `LastProcessedSha`. It is separate from `Repository.LastIndexedCommit`, which is the publish checkpoint and moves only when a knowledge version publishes.
- **Atomic save with compare-and-set.** Commits, file changes and the checkpoint are written in one transaction. The checkpoint moves only if it still equals the previous SHA the run read. If another writer won, the transaction rolls back and the run does not report the range as new. A failure leaves the checkpoint, so the next run reports the same range.
- **Baseline on first run.** With no checkpoint, the run records a baseline and reports no commits. The baseline is `Repository.LastIndexedCommit` when set, otherwise the head. There is **no history backfill**: commit rows exist only for commits after the baseline. This keeps the first run small and cannot create duplicates.
- **Force-push.** If the checkpoint SHA is no longer an ancestor of the head (`git merge-base --is-ancestor`), the run logs a warning with the repository id, re-baselines at the head without storing commits, and sets `ForcePushDetected`.
- **Per-run bounds.** At most `ChangeDetection:MaxCommitsPerRun` (default 500) commits, oldest first. The checkpoint advances to the last commit processed and the result carries `Truncated`; the next cycle continues.
- **Tables.** `git_commits` (id = `LinkSourceIds.ForCommit(repository, sha)`, unique `(RepositoryId, Sha)`), `git_commit_file_changes` (deterministic id, unique `(CommitId, Path)`) and `git_change_checkpoints`. Every table has non-null `WorkspaceId` and `RepositoryId`. Subjects are truncated. Rows are upserted by deterministic id, so a repeated range creates no duplicates.
- **Out of scope.** Detection enqueues no analysis. Affected-file analysis and staged publication are later M5 items.

## Consequences

- Commits before the baseline never get rows, so a pull request commit link to an older commit has no `GitCommitId`.
- A force-push loses the commits between the old checkpoint and the new head; already stored rows stay.
- The git change type is a small enum with a lookup from git's name-status letters, replacing string comparisons.
- The migration adds tables only; no existing table or migration changes.
