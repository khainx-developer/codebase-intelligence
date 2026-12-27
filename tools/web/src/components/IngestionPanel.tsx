import { useEffect, useRef, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { enqueueIngestionCall, getIngestionJobCall, listIngestionJobsCall } from "../api/resources";
import type { IngestionJobDto, Page } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { appendPage, hasMorePages, clampLimit } from "../lib/paging";
import { POLL_INTERVAL_MS, isTerminalStatus, shouldKeepPolling } from "../lib/polling";
import { isFullCommitSha } from "../lib/validation";
import { ErrorText, Field, LoadMore, Section, Warnings } from "./shared";

export function IngestionPanel({
  client,
  workspaceId,
  repositoryId,
  onJobFinished,
}: {
  client: ApiClient;
  workspaceId: string;
  repositoryId: string;
  onJobFinished?: () => void;
}) {
  const [commitSha, setCommitSha] = useState("");
  const [watchedId, setWatchedId] = useState<string | null>(null);
  const [watched, setWatched] = useState<IngestionJobDto | null>(null);
  const [listVersion, setListVersion] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  // A ref keeps the polling effect from restarting when the parent re-renders with a new callback.
  const onJobFinishedRef = useRef(onJobFinished);
  onJobFinishedRef.current = onJobFinished;

  // NFR-4: poll the watched job every 5 seconds until it reaches a terminal state.
  useEffect(() => {
    if (watchedId === null) {
      return undefined;
    }
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;

    async function tick() {
      try {
        const job = await getIngestionJobCall(client, workspaceId, repositoryId, watchedId as string);
        if (cancelled) {
          return;
        }
        setWatched(job);
        setError(null);
        if (shouldKeepPolling(job)) {
          timer = setTimeout(() => void tick(), POLL_INTERVAL_MS);
        } else {
          setListVersion((version) => version + 1);
          onJobFinishedRef.current?.();
        }
      } catch (failure) {
        if (!cancelled) {
          setError(messageForError(failure));
        }
      }
    }

    void tick();
    return () => {
      cancelled = true;
      if (timer !== undefined) {
        clearTimeout(timer);
      }
    };
  }, [client, workspaceId, repositoryId, watchedId]);

  async function start(event: FormEvent) {
    event.preventDefault();
    if (commitSha.trim() !== "" && !isFullCommitSha(commitSha)) {
      setError("Enter the full 40-character commit SHA, or leave it empty for the latest commit.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const job = await enqueueIngestionCall(client, workspaceId, repositoryId, commitSha.trim().toLowerCase());
      setWatched(job);
      setWatchedId(idOf(job.id));
      setListVersion((version) => version + 1);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section title="Ingestion">
      <p className="hint">
        Index and embed queues an ingestion job. Once it stores the chunks, the Worker fills in their embeddings
        in the background, so keep the Worker running. Jobs stay Queued until the Worker is running. Status
        updates every 5 seconds until the job finishes.
      </p>
      <form onSubmit={start}>
        <Field label="Full commit SHA (empty = latest on the default branch)">
          <input value={commitSha} onChange={(event) => setCommitSha(event.target.value)} spellCheck={false} />
        </Field>
        <button type="submit" disabled={busy}>
          Index and embed
        </button>
      </form>
      <ErrorText message={error} />
      {watched ? <JobStatus job={watched} polling={shouldKeepPolling(watched)} /> : null}
      <JobList
        client={client}
        workspaceId={workspaceId}
        repositoryId={repositoryId}
        reloadVersion={listVersion}
        onWatch={(job) => {
          setWatched(job);
          setWatchedId(idOf(job.id));
        }}
      />
    </Section>
  );
}

function JobStatus({ job, polling }: { job: IngestionJobDto; polling: boolean }) {
  return (
    <dl className="job-status" aria-live="polite">
      <dt>Status</dt>
      <dd>
        {job.status}
        {polling ? " (checking every 5 seconds)" : isTerminalStatus(job.status) ? " (finished)" : ""}
      </dd>
      <dt>Phase</dt>
      <dd>{job.phase}</dd>
      <dt>Commit</dt>
      <dd>
        <code>{job.targetCommitSha || "latest"}</code>
      </dd>
      <dt>Attempts</dt>
      <dd>{job.attempts}</dd>
      <dt>Next attempt</dt>
      <dd>{job.nextAttemptAt ? new Date(job.nextAttemptAt).toLocaleString() : "None"}</dd>
      <dt>Error</dt>
      <dd>{job.error ?? "None"}</dd>
    </dl>
  );
}

function JobList({
  client,
  workspaceId,
  repositoryId,
  reloadVersion,
  onWatch,
}: {
  client: ApiClient;
  workspaceId: string;
  repositoryId: string;
  reloadVersion: number;
  onWatch: (job: IngestionJobDto) => void;
}) {
  const [jobs, setJobs] = useState<IngestionJobDto[]>([]);
  const [page, setPage] = useState<Page<IngestionJobDto> | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const limit = clampLimit(50);

  async function load(cursor: string | null) {
    setLoading(true);
    try {
      const next = await listIngestionJobsCall(client, workspaceId, repositoryId, { limit, cursor });
      setPage(next);
      setJobs((shown) => (cursor === null ? next.items : appendPage(shown, next)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load(null);
    // Reload the first page when a job starts or finishes (reloadVersion) or the repository changes.
  }, [client, workspaceId, repositoryId, reloadVersion]);

  return (
    <div>
      <h3>Ingestion jobs (newest first)</h3>
      <table>
        <thead>
          <tr>
            <th>Created</th>
            <th>Commit</th>
            <th>Status</th>
            <th>Phase</th>
            <th>Attempts</th>
            <th>Action</th>
          </tr>
        </thead>
        <tbody>
          {jobs.map((job) => (
            <tr key={idOf(job.id)}>
              <td>{new Date(job.createdAt).toLocaleString()}</td>
              <td>
                <code>{job.targetCommitSha.slice(0, 12) || "latest"}</code>
              </td>
              <td>{job.status}</td>
              <td>{job.phase}</td>
              <td>{job.attempts}</td>
              <td>
                <button type="button" className="secondary" onClick={() => onWatch(job)}>
                  Watch
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {jobs.length === 0 && !loading ? <p className="hint">No ingestion jobs yet.</p> : null}
      {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
      <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void load(page?.nextCursor ?? null)} />
      <ErrorText message={error} />
    </div>
  );
}
