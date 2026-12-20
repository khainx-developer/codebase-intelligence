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
            workspaceKey={session.workspaceKey}
            onWorkspaceKey={(key) => setSession((current) => ({ ...current, workspaceKey: key }))}
            onBack={() => {
              setWorkspace(null);
              setSession((current) => ({ ...current, workspaceKey: "" }));
            }}
          />
        ) : (
          <>
            <h2 className="page-title">Workspaces</h2>
            <WorkspacePanel
              adminClient={adminClient}
              onOpen={(next) => {
                setSession((current) => ({ ...current, workspaceKey: "" }));
                setWorkspace(next);
              }}
            />
          </>
        )}
      </main>
    </div>
  );
}
