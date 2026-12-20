import { useMemo, useState } from "react";
import { createApiClient } from "./api/client";
import { ApiKeyPanel } from "./components/ApiKeyPanel";
import { ExplorerPanel } from "./components/ExplorerPanel";
import { RepositoryPanel } from "./components/RepositoryPanel";
import { EMPTY_SESSION, SessionPanel, type Session } from "./components/SessionPanel";
import { WorkspacePanel } from "./components/WorkspacePanel";

type View = "workspace" | "repositories" | "keys" | "explorer";

const VIEWS: Array<{ id: View; label: string }> = [
  { id: "workspace", label: "Workspace" },
  { id: "repositories", label: "Repositories and ingestion" },
  { id: "keys", label: "API keys" },
  { id: "explorer", label: "Explorer" },
];

export function App() {
  const [session, setSession] = useState<Session>(EMPTY_SESSION);
  const [view, setView] = useState<View>("workspace");

  // SEC-6: every request goes to the same-origin /api path, which the dev proxy forwards to the API.
  const adminClient = useMemo(
    () => createApiClient({ getApiKey: () => session.adminSecret }),
    [session.adminSecret],
  );
  const workspaceClient = useMemo(
    () => createApiClient({ getApiKey: () => session.workspaceKey }),
    [session.workspaceKey],
  );

  return (
    <div className="layout">
      <aside>
        <h1>Codebase Intelligence</h1>
        <SessionPanel session={session} onChange={setSession} />
      </aside>
      <main>
        <nav aria-label="Sections">
          {VIEWS.map((item) => (
            <button
              key={item.id}
              type="button"
              aria-current={view === item.id ? "page" : undefined}
              className={view === item.id ? "tab active" : "tab"}
              onClick={() => setView(item.id)}
            >
              {item.label}
            </button>
          ))}
        </nav>
        {view === "workspace" ? (
          <WorkspacePanel
            adminClient={adminClient}
            hasAdminSecret={session.adminSecret !== ""}
            workspaceId={session.workspaceId}
            onWorkspaceId={(id) => setSession((current) => ({ ...current, workspaceId: id }))}
          />
        ) : null}
        {view === "repositories" ? (
          <RepositoryPanel
            client={workspaceClient}
            workspaceId={session.workspaceId}
            hasKey={session.workspaceKey !== ""}
          />
        ) : null}
        {view === "keys" ? (
          <ApiKeyPanel
            adminClient={adminClient}
            hasAdminSecret={session.adminSecret !== ""}
            workspaceId={session.workspaceId}
            onUseKey={(secret) => setSession((current) => ({ ...current, workspaceKey: secret }))}
          />
        ) : null}
        {view === "explorer" ? (
          <ExplorerPanel
            client={workspaceClient}
            workspaceId={session.workspaceId}
            hasKey={session.workspaceKey !== ""}
          />
        ) : null}
      </main>
    </div>
  );
}
