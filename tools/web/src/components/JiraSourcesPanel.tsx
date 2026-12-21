import { Fragment, useEffect, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import {
  createJiraSourceCall,
  deleteJiraSourceCall,
  listJiraSourcesCall,
  updateJiraSourceCall,
} from "../api/resources";
import type { JiraSourceDto, JiraSourceInput } from "../api/types";
import { messageForAdminError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { validateJiraSourceForm, type JiraSourceForm } from "../lib/jiraSource";
import { ErrorText, Field, Section } from "./shared";

const EMPTY_FORM: JiraSourceForm = {
  siteUrl: "",
  email: "",
  projectKey: "",
  acceptanceCriteriaFieldId: "",
  apiToken: "",
};

// Admin only (SEC-1). The token is typed here, sent once, and cleared from the form; the API never returns it (ADR 0035).
export function JiraSourcesPanel({ adminClient, workspaceId }: { adminClient: ApiClient; workspaceId: string }) {
  const [sources, setSources] = useState<JiraSourceDto[]>([]);
  const [form, setForm] = useState<JiraSourceForm>(EMPTY_FORM);
  const [enabled, setEnabled] = useState(true);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editForm, setEditForm] = useState<JiraSourceForm>(EMPTY_FORM);
  const [editEnabled, setEditEnabled] = useState(true);
  const [pendingDeleteId, setPendingDeleteId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function load() {
    try {
      setSources(await listJiraSourcesCall(adminClient, workspaceId));
      setError(null);
    } catch (failure) {
      setError(messageForAdminError(failure));
    }
  }

  useEffect(() => {
    void load();
    // Reload when the workspace changes, not on every render.
  }, [workspaceId]);

  async function create(event: FormEvent) {
    event.preventDefault();
    const problem = validateJiraSourceForm(form, "create");
    if (problem) {
      setError(problem);
      return;
    }
    const input: JiraSourceInput = {
      siteUrl: form.siteUrl.trim(),
      email: form.email.trim(),
      projectKey: form.projectKey.trim(),
      acceptanceCriteriaFieldId: form.acceptanceCriteriaFieldId.trim(),
      enabled,
      apiToken: form.apiToken,
    };
    setBusy(true);
    setError(null);
    try {
      await createJiraSourceCall(adminClient, workspaceId, input);
      setForm(EMPTY_FORM);
      setEnabled(true);
      await load();
    } catch (failure) {
      setError(messageForAdminError(failure));
    } finally {
      setBusy(false);
    }
  }

  function startEdit(source: JiraSourceDto) {
    setEditingId(idOf(source.id));
    setEditEnabled(source.enabled);
    setPendingDeleteId(null);
    setEditForm({
      siteUrl: source.siteUrl,
      email: source.email,
      projectKey: source.projectKey,
      acceptanceCriteriaFieldId: source.acceptanceCriteriaFieldId,
      apiToken: "",
    });
    setError(null);
  }

  async function saveEdit(event: FormEvent, source: JiraSourceDto) {
    event.preventDefault();
    const problem = validateJiraSourceForm(editForm, "edit");
    if (problem) {
      setError(problem);
      return;
    }
    const input: JiraSourceInput = {
      siteUrl: editForm.siteUrl.trim(),
      email: editForm.email.trim(),
      projectKey: source.projectKey,
      acceptanceCriteriaFieldId: editForm.acceptanceCriteriaFieldId.trim(),
      enabled: editEnabled,
      // Empty keeps the stored token; the API ignores an empty value.
      apiToken: editForm.apiToken === "" ? undefined : editForm.apiToken,
    };
    setBusy(true);
    setError(null);
    try {
      await updateJiraSourceCall(adminClient, workspaceId, idOf(source.id), input);
      setEditingId(null);
      setEditForm(EMPTY_FORM);
      await load();
    } catch (failure) {
      setError(messageForAdminError(failure));
    } finally {
      setBusy(false);
    }
  }

  async function remove(sourceId: string) {
    setBusy(true);
    setError(null);
    try {
      await deleteJiraSourceCall(adminClient, workspaceId, sourceId);
      setPendingDeleteId(null);
      await load();
    } catch (failure) {
      setError(messageForAdminError(failure));
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Section title="Jira sources">
        <p className="hint">
          One source per Jira project. Each source has its own account and token. Tokens are stored on this machine and
          are never shown again.
        </p>
        {sources.length === 0 ? <p>No Jira sources yet. Add one below.</p> : null}
        {sources.length > 0 ? (
          <table>
            <thead>
              <tr>
                <th>Project</th>
                <th>Site</th>
                <th>Account</th>
                <th>Token</th>
                <th>Enabled</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {sources.map((source) => {
                const id = idOf(source.id);
                const editing = editingId === id;
                return (
                  <Fragment key={id}>
                    <tr>
                      <td>
                        <code>{source.projectKey}</code>
                      </td>
                      <td>{source.siteUrl}</td>
                      <td>{source.email}</td>
                      <td>{source.tokenSet ? "Stored" : "Not set"}</td>
                      <td>{source.enabled ? "Yes" : "No"}</td>
                      <td>
                        {editing ? null : (
                          <>
                            <button type="button" className="secondary" disabled={busy} onClick={() => startEdit(source)}>
                              Edit
                            </button>{" "}
                            {pendingDeleteId === id ? (
                              <>
                                <span>Delete this source and its token?</span>{" "}
                                <button type="button" disabled={busy} onClick={() => void remove(id)}>
                                  Confirm delete
                                </button>{" "}
                                <button type="button" className="secondary" onClick={() => setPendingDeleteId(null)}>
                                  Cancel
                                </button>
                              </>
                            ) : (
                              <button type="button" className="secondary" disabled={busy} onClick={() => setPendingDeleteId(id)}>
                                Delete
                              </button>
                            )}
                          </>
                        )}
                      </td>
                    </tr>
                    {editing ? (
                      <tr>
                        <td colSpan={6}>
                          <form onSubmit={(event) => void saveEdit(event, source)} aria-label={`Edit ${source.projectKey}`}>
                            <JiraSourceFields
                              values={editForm}
                              onChange={setEditForm}
                              mode="edit"
                              enabled={editEnabled}
                              onEnabledChange={setEditEnabled}
                            />
                            <button type="submit" disabled={busy}>
                              Save changes
                            </button>{" "}
                            <button type="button" className="secondary" onClick={() => setEditingId(null)}>
                              Cancel
                            </button>
                          </form>
                        </td>
                      </tr>
                    ) : null}
                  </Fragment>
                );
              })}
            </tbody>
          </table>
        ) : null}
        <ErrorText message={error} />
      </Section>
      <Section title="Add a Jira project">
        <form onSubmit={create} aria-label="Add a Jira project">
          <JiraSourceFields
            values={form}
            onChange={setForm}
            mode="create"
            enabled={enabled}
            onEnabledChange={setEnabled}
          />
          <button type="submit" disabled={busy}>
            Add Jira project
          </button>
        </form>
      </Section>
    </>
  );
}

// One field set for both forms. In edit mode the project key is shown read-only in the table, so it is not repeated here.
function JiraSourceFields({
  values,
  onChange,
  mode,
  enabled,
  onEnabledChange,
}: {
  values: JiraSourceForm;
  onChange: (next: JiraSourceForm) => void;
  mode: "create" | "edit";
  enabled: boolean;
  onEnabledChange: (value: boolean) => void;
}) {
  const set = (patch: Partial<JiraSourceForm>) => onChange({ ...values, ...patch });
  return (
    <>
      <Field label="Site URL">
        <input
          placeholder="https://example.atlassian.net"
          value={values.siteUrl}
          onChange={(event) => set({ siteUrl: event.target.value })}
        />
      </Field>
      <Field label="Account email">
        <input value={values.email} onChange={(event) => set({ email: event.target.value })} />
      </Field>
      {mode === "create" ? (
        <Field label="Project key">
          <input placeholder="PAY" value={values.projectKey} onChange={(event) => set({ projectKey: event.target.value })} />
          <small className="hint">Uppercase letters and digits. It cannot be changed later.</small>
        </Field>
      ) : null}
      <Field label="Acceptance criteria field (optional)">
        <input
          placeholder="customfield_10042"
          value={values.acceptanceCriteriaFieldId}
          onChange={(event) => set({ acceptanceCriteriaFieldId: event.target.value })}
        />
        <small className="hint">Leave empty if this site has no acceptance criteria field.</small>
      </Field>
      <Field label={mode === "create" ? "API token" : "New API token"}>
        <input
          type="password"
          autoComplete="new-password"
          value={values.apiToken}
          onChange={(event) => set({ apiToken: event.target.value })}
        />
        <small className="hint">
          {mode === "create"
            ? "Required. Create one in your Atlassian account settings."
            : "Leave empty to keep the stored token."}
        </small>
      </Field>
      <label className="field">
        <input type="checkbox" checked={enabled} onChange={(event) => onEnabledChange(event.target.checked)} />
        <span>Sync this project</span>
      </label>
    </>
  );
}
