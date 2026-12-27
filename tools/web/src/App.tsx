import { useMemo, useState } from "react";
import { createApiClient } from "./api/client";
import { listWorkspacesCall } from "./api/resources";
import type { WorkspaceDto } from "./api/types";
import { EMPTY_SESSION, SignInPanel, type Session } from "./components/SessionPanel";
import { WorkspacePage } from "./components/WorkspacePage";
import { WorkspacePanel } from "./components/WorkspacePanel";
import { idOf } from "./lib/ids";
import { signInResultFor } from "./lib/signin";

export function App() {
  const [session, setSession] = useState<Session>(EMPTY_SESSION);
  const [secretInput, setSecretInput] = useState("");
  const [signingIn, setSigningIn] = useState(false);
  const [signInError, setSignInError] = useState<string | null>(null);
  const [workspace, setWorkspace] = useState<WorkspaceDto | null>(null);
  // One workspace key per workspace, kept in memory only (SEC-3), so opening another workspace and back keeps it.
  const [workspaceKeys, setWorkspaceKeys] = useState<Record<string, string>>({});

  // SEC-6: every request goes to the same-origin /api path, which the dev proxy forwards to the API.
  const adminClient = useMemo(
    () => createApiClient({ getApiKey: () => session.adminSecret }),
    [session.adminSecret],
  );

  async function signIn() {
    const secret = secretInput.trim();
    setSigningIn(true);
    setSignInError(null);
    let failure: unknown | null = null;
    try {
      await listWorkspacesCall(createApiClient({ getApiKey: () => secret }), { limit: 1 });
    } catch (error) {
      failure = error;
    }
    const result = signInResultFor(failure);
    if (result.kind === "signed-in") {
      setSession({ ...EMPTY_SESSION, adminSecret: secret });
    } else {
      setSignInError(result.message);
    }
    setSecretInput("");
    setSigningIn(false);
  }

  function signOut() {
    setSession(EMPTY_SESSION);
    setWorkspaceKeys({});
    setWorkspace(null);
    setSignInError(null);
  }

  if (session.adminSecret === "") {
    return (
      <SignInPanel
        secret={secretInput}
        busy={signingIn}
        error={signInError}
        onSecret={setSecretInput}
        onSubmit={() => void signIn()}
      />
    );
  }

  return (
    <div className="admin-shell">
      <aside>
        <h1>Codebase Intelligence</h1>
        <nav aria-label="Sections">
          <button
            type="button"
            aria-current="page"
            className="side-link active"
            onClick={() => setWorkspace(null)}
          >
            Workspaces
          </button>
        </nav>
        <button type="button" className="secondary sign-out" onClick={signOut}>
          Sign out
        </button>
      </aside>
      <main>
        {workspace ? (
          <WorkspacePage
            key={idOf(workspace.id)}
            workspace={workspace}
            adminClient={adminClient}
            workspaceKey={workspaceKeys[idOf(workspace.id)] ?? ""}
            onWorkspaceKey={(key) =>
              setWorkspaceKeys((current) => ({ ...current, [idOf(workspace.id)]: key }))
            }
            onBack={() => {
              setWorkspace(null);
            }}
          />
        ) : (
          <>
            <h2 className="page-title">Workspaces</h2>
            <WorkspacePanel
              adminClient={adminClient}
              onOpen={(next) => {
                setWorkspace(next);
              }}
            />
          </>
        )}
      </main>
    </div>
  );
}
