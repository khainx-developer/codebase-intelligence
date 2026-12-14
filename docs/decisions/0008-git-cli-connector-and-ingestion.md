# 0008 Git CLI connector and ingestion

Status: Accepted (M1.2)

## Context

M1.2 needs repository registration, git-backed file enumeration at a commit, and a worker pipeline that publishes knowledge versions transactionally.

## Decision

- Use the `git` executable (not LibGit2Sharp). Mirrors live at `Git:MirrorRoot/<RepositoryId>.git`.
- Process safety: `ArgumentList` only, `--` before user values, `GIT_TERMINAL_PROMPT=0`, `GIT_ALLOW_PROTOCOL=file:http:https:git`, timeout with process-tree kill.
- Exclusions: directory segments `.git`, `bin`, `obj`, `node_modules`; symlinks and submodules; binary detection via `cat-file --batch` (8 KiB probe); default max file size 1 MiB (configurable).
- Registration allows `http`/`https`/`git` URLs and absolute local paths under `Registration:AllowedLocalRoots` (default empty).
- API enqueues ingestion jobs; Worker polls. One active job per repository (partial unique index on `Queued`/`Running`). Retries: max 3 attempts (configurable), exponential backoff via `NextAttemptAt`.
- Transient git/process errors requeue; missing commit, bad location, git missing, and batch unique violations are permanent (`IngestionPermanentException`).
- Successful publish updates `KnowledgeVersion` to `Published` and `Repository.LastIndexedCommit` in one transaction. Target commit equal to `LastIndexedCommit` is a no-op.
- API authentication: workspace API keys and admin bootstrap key (ADR [0017](0017-api-key-auth.md)).

## Consequences

- Integration tests require `git` on PATH.
- Worker hosts need `Database`, `Git`, `Ingestion`, and `ArtifactStore` configuration.