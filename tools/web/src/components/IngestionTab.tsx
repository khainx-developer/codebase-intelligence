import { useEffect, useState } from "react";
import type { ApiClient } from "../api/client";
import { listRepositoriesCall } from "../api/resources";
import type { RepositorySummaryDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { IngestionPanel } from "./IngestionPanel";
import { ErrorText, Field, NeedsKey, Section } from "./shared";

export function IngestionTab({
  client,
  workspaceId,
  hasKey,
}: {
  client: ApiClient;
  workspaceId: string;
  hasKey: boolean;
}) {
  const [repos, setRepos] = useState<RepositorySummaryDto[]>([]);
  const [repositoryId, setRepositoryId] = useState("");
  const [truncated, setTruncated] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!hasKey) {
      return;
    }
    // NFR-3: ask for the API maximum of 200 at once.
    listRepositoriesCall(client, workspaceId, { limit: 200 })
      .then((page) => {
        setRepos(page.items);
        setTruncated(page.nextCursor !== null);
        setRepositoryId((current) => (current === "" && page.items[0] ? idOf(page.items[0].id) : current));
        setError(null);
      })
      .catch((failure: unknown) => setError(messageForError(failure)));
  }, [client, workspaceId, hasKey]);

  if (!hasKey) {
    return <NeedsKey title="Ingestion" />;
  }

  return (
    <>
      <Section title="Project">
        <Field label="Project (repository)">
          <select value={repositoryId} onChange={(event) => setRepositoryId(event.target.value)}>
            {repos.map((repo) => (
              <option key={idOf(repo.id)} value={idOf(repo.id)}>
                {repo.name}
              </option>
            ))}
          </select>
        </Field>
        {repos.length === 0 && error === null ? <p className="hint">Register a project first.</p> : null}
        {truncated ? <p className="warning">Only the first 200 projects are listed.</p> : null}
        <ErrorText message={error} />
      </Section>
      {repositoryId !== "" ? (
        <IngestionPanel key={repositoryId} client={client} workspaceId={workspaceId} repositoryId={repositoryId} />
      ) : null}
    </>
  );
}
