import { useEffect, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { createApiKeyCall, getRepositoryCall, listRepositoriesCall, registerRepositoryCall } from "../api/resources";
import type { RepositoryDto, RepositorySummaryDto, Page } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { appendPage, clampLimit, hasMorePages } from "../lib/paging";
import { requireText } from "../lib/validation";
import { ErrorText, Field, LimitSelect, LoadMore, Section, Warnings } from "./shared";

export function RepositoryPanel({
  client,
  adminClient,
  workspaceId,
  hasKey,
  onUseKey,
}: {
  client: ApiClient;
  adminClient: ApiClient;
  workspaceId: string;
  hasKey: boolean;
  onUseKey: (secret: string) => void;
}) {
  const [listVersion, setListVersion] = useState(0);
  const ready = hasKey && workspaceId !== "";
  return (
    <>
      {ready ? null : <CreateKeyForProjects adminClient={adminClient} workspaceId={workspaceId} onUseKey={onUseKey} />}
      {ready ? (
        <RegisterForm
          client={client}
          workspaceId={workspaceId}
          onRegistered={() => setListVersion((version) => version + 1)}
        />
      ) : null}
      {ready ? (
        <RepositoryList key={`${workspaceId}-${listVersion}`} client={client} workspaceId={workspaceId} />
      ) : null}
    </>
  );
}

// Registering a project needs a workspace key, not the admin secret. The admin creates one here and uses it
// for this session only; the secret is kept in memory like any other key.
function CreateKeyForProjects({
  adminClient,
  workspaceId,
  onUseKey,
}: {
  adminClient: ApiClient;
  workspaceId: string;
  onUseKey: (secret: string) => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function create() {
    setBusy(true);
    setError(null);
    try {
      const stamp = new Date().toISOString().slice(0, 16).replace("T", " ");
      const key = await createApiKeyCall(adminClient, workspaceId, `ui session ${stamp}`, null);
      onUseKey(key.secret);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section title="Projects">
      <p className="hint">
        Registering a project needs a workspace key. Create one for this session, and it will be used here
        automatically. It appears in API keys, where you can revoke it.
      </p>
      <button type="button" disabled={busy} onClick={() => void create()}>
        Create workspace key and continue
      </button>
      <ErrorText message={error} />
    </Section>
  );
}

function RegisterForm({
  client,
  workspaceId,
  onRegistered,
}: {
  client: ApiClient;
  workspaceId: string;
  onRegistered: () => void;
}) {
  const [name, setName] = useState("");
  const [location, setLocation] = useState("");
  const [defaultBranch, setDefaultBranch] = useState("main");
  const [registered, setRegistered] = useState<RepositoryDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function register(event: FormEvent) {
    event.preventDefault();
    const problem = requireText(name, "Name") ?? requireText(location, "Location") ?? requireText(defaultBranch, "Default branch");
    if (problem) {
      setError(problem);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      setRegistered(
        await registerRepositoryCall(client, workspaceId, {
          name: name.trim(),
          location: location.trim(),
          defaultBranch: defaultBranch.trim(),
        }),
      );
      onRegistered();
    } catch (failure) {
      setRegistered(null);
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section title="Register a repository">
      <p className="hint">Location: an http, https or git URL, or an absolute local path as the API and Worker see it. In the release stack, local repositories are mounted under /repos, for example /repos/my-repo.</p>
      <form onSubmit={register}>
        <Field label="Name">
          <input value={name} onChange={(event) => setName(event.target.value)} />
        </Field>
        <Field label="Location">
          <input value={location} onChange={(event) => setLocation(event.target.value)} spellCheck={false} />
        </Field>
        <Field label="Default branch">
          <input value={defaultBranch} onChange={(event) => setDefaultBranch(event.target.value)} />
        </Field>
        <button type="submit" disabled={busy}>
          Register
        </button>
      </form>
      {registered ? (
        <p role="status">
          Registered <strong>{registered.name}</strong>. Open it in the list below.
        </p>
      ) : null}
      <ErrorText message={error} />
    </Section>
  );
}

function RepositoryList({ client, workspaceId }: { client: ApiClient; workspaceId: string }) {
  const [limit, setLimit] = useState(50);
  const [repos, setRepos] = useState<RepositorySummaryDto[]>([]);
  const [page, setPage] = useState<Page<RepositorySummaryDto> | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(cursor: string | null) {
    setLoading(true);
    try {
      const next = await listRepositoriesCall(client, workspaceId, { limit: clampLimit(limit), cursor });
      setPage(next);
      setRepos((shown) => (cursor === null ? next.items : appendPage(shown, next)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    setRepos([]);
    void load(null);
    // Reload the first page when the page size changes.
  }, [limit]);

  return (
    <>
      <Section title="Repositories">
        <LimitSelect value={limit} onChange={setLimit} />
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>Default branch</th>
              <th>Last indexed commit</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            {repos.map((repo) => (
              <tr key={idOf(repo.id)}>
                <td>{repo.name}</td>
                <td>{repo.defaultBranch}</td>
                <td>{repo.lastIndexedCommit ? <code>{repo.lastIndexedCommit.slice(0, 12)}</code> : "Not indexed"}</td>
                <td>
                  <button type="button" className="secondary" onClick={() => setSelectedId(idOf(repo.id))}>
                    Open
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
        <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void load(page?.nextCursor ?? null)} />
        <ErrorText message={error} />
      </Section>
      {selectedId ? (
        <RepositoryDetail
          key={selectedId}
          client={client}
          workspaceId={workspaceId}
          repositoryId={selectedId}
        />
      ) : null}
    </>
  );
}

function RepositoryDetail({
  client,
  workspaceId,
  repositoryId,
}: {
  client: ApiClient;
  workspaceId: string;
  repositoryId: string;
}) {
  const [repo, setRepo] = useState<RepositoryDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    getRepositoryCall(client, workspaceId, repositoryId)
      .then((value) => {
        if (!cancelled) {
          setRepo(value);
          setError(null);
        }
      })
      .catch((failure: unknown) => {
        if (!cancelled) {
          setRepo(null);
          setError(messageForError(failure));
        }
      });
    return () => {
      cancelled = true;
    };
  }, [client, workspaceId, repositoryId]);

  return (
    <>
      <Section title="Repository detail">
        {repo ? (
          <dl>
            <dt>Name</dt>
            <dd>{repo.name}</dd>
            <dt>Location</dt>
            <dd>
              <code>{repo.location}</code>
            </dd>
            <dt>Default branch</dt>
            <dd>{repo.defaultBranch}</dd>
            <dt>Last indexed commit</dt>
            <dd>{repo.lastIndexedCommit ?? "Not indexed"}</dd>
            <dt>Created</dt>
            <dd>{new Date(repo.createdAt).toLocaleString()}</dd>
          </dl>
        ) : null}
        <ErrorText message={error} />
      </Section>
    </>
  );
}
