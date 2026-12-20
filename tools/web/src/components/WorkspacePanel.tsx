import { useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { createWorkspaceCall, getWorkspaceCall } from "../api/resources";
import type { WorkspaceDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { requireText } from "../lib/validation";
import { ErrorText, Field, Section } from "./shared";

export function WorkspacePanel({
  adminClient,
  hasAdminSecret,
  workspaceId,
  onWorkspaceId,
}: {
  adminClient: ApiClient;
  hasAdminSecret: boolean;
  workspaceId: string;
  onWorkspaceId: (id: string) => void;
}) {
  const [name, setName] = useState("");
  const [created, setCreated] = useState<WorkspaceDto | null>(null);
  const [viewed, setViewed] = useState<WorkspaceDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function create(event: FormEvent) {
    event.preventDefault();
    const problem = !hasAdminSecret ? "Enter the admin secret in the session panel first." : requireText(name, "Name");
    if (problem) {
      setError(problem);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const workspace = await createWorkspaceCall(adminClient, name.trim());
      setCreated(workspace);
      onWorkspaceId(idOf(workspace.id));
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  async function view() {
    const problem = !hasAdminSecret
      ? "Enter the admin secret in the session panel first."
      : requireText(workspaceId, "Workspace ID");
    if (problem) {
      setError(problem);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      setViewed(await getWorkspaceCall(adminClient, workspaceId));
    } catch (failure) {
      setViewed(null);
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Section title="Create a workspace">
        <form onSubmit={create}>
          <Field label="Workspace name">
            <input value={name} onChange={(event) => setName(event.target.value)} />
          </Field>
          <button type="submit" disabled={busy}>
            Create workspace
          </button>
        </form>
        {created ? (
          <p role="status">
            Created <strong>{created.name}</strong>. Workspace ID: <code>{idOf(created.id)}</code>. The session now uses
            this ID.
          </p>
        ) : null}
      </Section>

      <Section title="View a workspace">
        <p className="hint">Uses the Workspace ID from the session panel.</p>
        <button type="button" onClick={view} disabled={busy}>
          Show workspace
        </button>
        {viewed ? (
          <dl>
            <dt>Name</dt>
            <dd>{viewed.name}</dd>
            <dt>ID</dt>
            <dd>
              <code>{idOf(viewed.id)}</code>
            </dd>
            <dt>Created</dt>
            <dd>{new Date(viewed.createdAt).toLocaleString()}</dd>
          </dl>
        ) : null}
        <ErrorText message={error} />
      </Section>
    </>
  );
}
