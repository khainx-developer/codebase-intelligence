import { useMemo, useState } from "react";
import { createApiClient } from "../api/client";
import type { ApiClient } from "../api/client";
import type { WorkspaceDto } from "../api/types";
import { idOf } from "../lib/ids";
import { ApiKeyPanel } from "./ApiKeyPanel";
import { ExplorerPanel } from "./ExplorerPanel";
import { IngestionTab } from "./IngestionTab";
import { JiraSourcesPanel } from "./JiraSourcesPanel";
import { RepositoryPanel } from "./RepositoryPanel";
import { Section } from "./shared";

type Tab = "overview" | "projects" | "ingestion" | "jira" | "keys" | "explorer";

const TABS: Array<{ id: Tab; label: string }> = [
  { id: "overview", label: "Overview" },
  { id: "projects", label: "Projects" },
  { id: "ingestion", label: "Ingestion" },
  { id: "jira", label: "Jira sources" },
  { id: "keys", label: "API keys" },
  { id: "explorer", label: "Explorer" },
];

export function WorkspacePage({
  workspace,
  adminClient,
  workspaceKey,
  onWorkspaceKey,
  onBack,
}: {
  workspace: WorkspaceDto;
  adminClient: ApiClient;
  workspaceKey: string;
  onWorkspaceKey: (key: string) => void;
  onBack: () => void;
}) {
  const [tab, setTab] = useState<Tab>("overview");
  const workspaceId = idOf(workspace.id);
  const hasKey = workspaceKey !== "";
  const workspaceClient = useMemo(() => createApiClient({ getApiKey: () => workspaceKey }), [workspaceKey]);

  return (
    <>
      <div className="row page-header">
        <button type="button" className="secondary" onClick={onBack}>
          All workspaces
        </button>
        <h2>{workspace.name}</h2>
      </div>
      <nav aria-label="Workspace sections">
        {TABS.map((item) => (
          <button
            key={item.id}
            type="button"
            aria-current={tab === item.id ? "page" : undefined}
            className={tab === item.id ? "tab active" : "tab"}
            onClick={() => setTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </nav>
      {tab === "overview" ? (
        <Section title="Overview">
          <dl>
            <dt>Name</dt>
            <dd>{workspace.name}</dd>
            <dt>ID</dt>
            <dd>
              <code>{workspaceId}</code>
            </dd>
            <dt>Created</dt>
            <dd>{new Date(workspace.createdAt).toLocaleString()}</dd>
            <dt>Workspace key</dt>
            <dd>{hasKey ? "Set for this session" : "Not set. Create one in API keys."}</dd>
          </dl>
        </Section>
      ) : null}
      {tab === "projects" ? (
        <RepositoryPanel
          client={workspaceClient}
          adminClient={adminClient}
          workspaceId={workspaceId}
          hasKey={hasKey}
          onUseKey={onWorkspaceKey}
        />
      ) : null}
      {tab === "ingestion" ? (
        <IngestionTab client={workspaceClient} workspaceId={workspaceId} hasKey={hasKey} />
      ) : null}
      {tab === "jira" ? <JiraSourcesPanel adminClient={adminClient} workspaceId={workspaceId} /> : null}
      {tab === "keys" ? (
        <ApiKeyPanel
          adminClient={adminClient}
          hasAdminSecret
          workspaceId={workspaceId}
          onUseKey={onWorkspaceKey}
        />
      ) : null}
      {tab === "explorer" ? (
        <ExplorerPanel client={workspaceClient} workspaceId={workspaceId} hasKey={hasKey} />
      ) : null}
    </>
  );
}
