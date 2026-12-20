import { useEffect, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { createApiKeyCall, listApiKeysCall, revokeApiKeyCall } from "../api/resources";
import type { ApiKeyDto, CreatedApiKeyDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { keyStatus } from "../lib/keys";
import { requireText } from "../lib/validation";
import { ErrorText, Field, Section } from "./shared";

export function ApiKeyPanel({
  adminClient,
  hasAdminSecret,
  workspaceId,
  onUseKey,
}: {
  adminClient: ApiClient;
  hasAdminSecret: boolean;
  workspaceId: string;
  onUseKey: (secret: string) => void;
}) {
  const [name, setName] = useState("");
  const [expiresLocal, setExpiresLocal] = useState("");
  const [created, setCreated] = useState<CreatedApiKeyDto | null>(null);
  const [copied, setCopied] = useState(false);
  const [keys, setKeys] = useState<ApiKeyDto[]>([]);
  const [pendingRevokeId, setPendingRevokeId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const ready = hasAdminSecret && workspaceId !== "";

  async function loadKeys() {
    if (!ready) {
      return;
    }
    try {
      setKeys(await listApiKeysCall(adminClient, workspaceId));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    }
  }

  useEffect(() => {
    void loadKeys();
    // Reload when the workspace or the admin secret changes, not on every render.
  }, [workspaceId, hasAdminSecret]);

  async function create(event: FormEvent) {
    event.preventDefault();
    const problem = !ready
      ? "Enter the admin secret and a workspace ID in the session panel first."
      : requireText(name, "Key name");
    if (problem) {
      setError(problem);
      return;
    }
    let expiresAt: string | null = null;
    if (expiresLocal !== "") {
      const parsed = new Date(expiresLocal);
      if (Number.isNaN(parsed.getTime())) {
        setError("Expiry is not a valid date and time.");
        return;
      }
      expiresAt = parsed.toISOString();
    }
    setBusy(true);
    setError(null);
    try {
      const key = await createApiKeyCall(adminClient, workspaceId, name.trim(), expiresAt);
      setCreated(key);
      setCopied(false);
      setName("");
      setExpiresLocal("");
      await loadKeys();
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  async function revoke(keyId: string) {
    setBusy(true);
    setError(null);
    try {
      await revokeApiKeyCall(adminClient, workspaceId, keyId);
      setPendingRevokeId(null);
      await loadKeys();
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setBusy(false);
    }
  }

  async function copySecret(secret: string) {
    try {
      await navigator.clipboard.writeText(secret);
      setCopied(true);
    } catch {
      setError("The browser blocked copying. Select the key and copy it by hand.");
    }
  }

  const now = new Date();

  return (
    <>
      <Section title="Create a workspace key">
        <form onSubmit={create}>
          <Field label="Key name">
            <input value={name} onChange={(event) => setName(event.target.value)} />
          </Field>
          <Field label="Expires (optional)">
            <input type="datetime-local" value={expiresLocal} onChange={(event) => setExpiresLocal(event.target.value)} />
          </Field>
          <button type="submit" disabled={busy}>
            Create key
          </button>
        </form>

        {created ? (
          <div role="alert" className="secret-once">
            <p>
              <strong>Copy this key now.</strong> It is shown once and cannot be shown again. Only its prefix stays
              in the list.
            </p>
            <code aria-label="New API key">{created.secret}</code>
            <div className="row">
              <button type="button" onClick={() => void copySecret(created.secret)}>
                Copy key
              </button>
              <button
                type="button"
                className="secondary"
                onClick={() => {
                  onUseKey(created.secret);
                  setCreated(null);
                }}
              >
                Use as workspace key
              </button>
              <button type="button" className="secondary" onClick={() => setCreated(null)}>
                I have copied it, hide it
              </button>
            </div>
            {copied ? <p role="status">Copied.</p> : null}
          </div>
        ) : null}
      </Section>

      <Section title="Workspace keys">
        {!ready ? <p className="hint">Enter the admin secret and a workspace ID in the session panel.</p> : null}
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>Prefix</th>
              <th>Created</th>
              <th>Expires</th>
              <th>Status</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            {keys.map((key) => {
              const id = idOf(key.id);
              const status = keyStatus(key, now);
              return (
                <tr key={id}>
                  <td>{key.name}</td>
                  <td>
                    <code>{key.prefix}</code>
                  </td>
                  <td>{new Date(key.createdAt).toLocaleString()}</td>
                  <td>{key.expiresAt ? new Date(key.expiresAt).toLocaleString() : "Never"}</td>
                  <td>{status}</td>
                  <td>
                    {status === "Revoked" ? null : pendingRevokeId === id ? (
                      <span className="row">
                        <button type="button" className="danger" disabled={busy} onClick={() => void revoke(id)}>
                          Confirm revoke
                        </button>
                        <button type="button" className="secondary" onClick={() => setPendingRevokeId(null)}>
                          Cancel
                        </button>
                      </span>
                    ) : (
                      <button type="button" className="danger" onClick={() => setPendingRevokeId(id)}>
                        Revoke
                      </button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
        <ErrorText message={error} />
      </Section>
    </>
  );
}
