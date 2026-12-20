import { useEffect, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { createWorkspaceCall, listWorkspacesCall } from "../api/resources";
import type { Page, WorkspaceDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { clampLimit, hasMorePages } from "../lib/paging";
import { requireText } from "../lib/validation";
import { filterWorkspacesByName, mergeWorkspacePage } from "../lib/workspaces";
import { ErrorText, Field, LoadMore, Section, Warnings } from "./shared";

export function WorkspacePanel({
  adminClient,
  onOpen,
}: {
  adminClient: ApiClient;
  onOpen: (workspace: WorkspaceDto) => void;
}) {
  const [workspaces, setWorkspaces] = useState<WorkspaceDto[]>([]);
  const [page, setPage] = useState<Page<WorkspaceDto> | null>(null);
  const [search, setSearch] = useState("");
  const [name, setName] = useState("");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [createError, setCreateError] = useState<string | null>(null);

  async function load(cursor: string | null) {
    setLoading(true);
    try {
      const next = await listWorkspacesCall(adminClient, { limit: clampLimit(50), cursor });
      setPage(next);
      setWorkspaces((shown) => (cursor === null ? next.items : mergeWorkspacePage(shown, next.items)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load(null);
  }, [adminClient]);

  async function create(event: FormEvent) {
    event.preventDefault();
    const problem = requireText(name, "Name");
    if (problem) {
      setCreateError(problem);
      return;
    }
    setLoading(true);
    setCreateError(null);
    try {
      const workspace = await createWorkspaceCall(adminClient, name.trim());
      setName("");
      onOpen(workspace);
    } catch (failure) {
      setCreateError(messageForError(failure));
      setLoading(false);
    }
  }

  const visible = filterWorkspacesByName(workspaces, search);

  return (
    <>
      <Section title="Create a workspace">
        <form onSubmit={create}>
          <Field label="Workspace name">
            <input value={name} onChange={(event) => setName(event.target.value)} />
          </Field>
          <button type="submit" disabled={loading}>
            Create workspace
          </button>
        </form>
        <ErrorText message={createError} />
      </Section>

      <Section title="Workspaces (newest first)">
        <Field label="Search by name (loaded workspaces only)">
          <input value={search} onChange={(event) => setSearch(event.target.value)} />
        </Field>
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>Created</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((workspace) => (
              <tr key={idOf(workspace.id)}>
                <td>{workspace.name}</td>
                <td>{new Date(workspace.createdAt).toLocaleString()}</td>
                <td>
                  <button type="button" className="secondary" onClick={() => onOpen(workspace)}>
                    Open
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {page && visible.length === 0 ? <p className="hint">No workspaces match.</p> : null}
        {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
        <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void load(page?.nextCursor ?? null)} />
        <ErrorText message={error} />
      </Section>
    </>
  );
}
