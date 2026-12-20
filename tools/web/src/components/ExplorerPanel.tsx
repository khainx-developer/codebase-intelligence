import { useEffect, useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import {
  findFilesCall,
  getDependenciesCall,
  getSymbolCall,
  listRepositoriesCall,
  searchSymbolsCall,
} from "../api/resources";
import { SOURCE_LANGUAGES, SYMBOL_KINDS, type DependencyEdgeDto, type FileDto, type Page, type RepositorySummaryDto, type SymbolDetailDto, type SymbolDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { appendPage, clampLimit, hasMorePages } from "../lib/paging";
import { requireText, validateDepth } from "../lib/validation";
import { ArchitecturePanel, ContextPanel } from "./ExplorerInsights";
import { ErrorText, Field, LimitSelect, LoadMore, RepoSelect, Section, Warnings } from "./shared";

type ExplorerTab = "symbols" | "files" | "architecture" | "context";

const TABS: Array<{ id: ExplorerTab; label: string }> = [
  { id: "symbols", label: "Symbols" },
  { id: "files", label: "Files" },
  { id: "architecture", label: "Architecture" },
  { id: "context", label: "Knowledge context" },
];

export function ExplorerPanel({ client, workspaceId, hasKey }: { client: ApiClient; workspaceId: string; hasKey: boolean }) {
  const [tab, setTab] = useState<ExplorerTab>("symbols");
  const [repos, setRepos] = useState<RepositorySummaryDto[]>([]);
  const [reposTruncated, setReposTruncated] = useState(false);
  const [reposError, setReposError] = useState<string | null>(null);
  const ready = hasKey && workspaceId !== "";

  useEffect(() => {
    if (!ready) {
      return;
    }
    // NFR-3: the repository filter list asks for the API maximum of 200 at once.
    listRepositoriesCall(client, workspaceId, { limit: 200 })
      .then((page) => {
        setRepos(page.items);
        setReposTruncated(page.nextCursor !== null);
        setReposError(null);
      })
      .catch((failure: unknown) => setReposError(messageForError(failure)));
  }, [client, workspaceId, ready]);

  if (!ready) {
    return (
      <Section title="Explorer">
        <p className="hint">Enter a Workspace ID and a workspace key in the session panel.</p>
      </Section>
    );
  }

  return (
    <>
      <Section title="Explorer">
        <div className="tabs" role="tablist">
          {TABS.map((item) => (
            <button
              key={item.id}
              type="button"
              role="tab"
              aria-selected={tab === item.id}
              className={tab === item.id ? "tab active" : "tab"}
              onClick={() => setTab(item.id)}
            >
              {item.label}
            </button>
          ))}
        </div>
        <RepoFilterNote repos={repos} truncated={reposTruncated} error={reposError} />
      </Section>
      {tab === "symbols" ? <SymbolSearch client={client} workspaceId={workspaceId} repos={repos} /> : null}
      {tab === "files" ? <FileSearch client={client} workspaceId={workspaceId} repos={repos} /> : null}
      {tab === "architecture" ? <ArchitecturePanel client={client} workspaceId={workspaceId} repos={repos} /> : null}
      {tab === "context" ? <ContextPanel client={client} workspaceId={workspaceId} repos={repos} /> : null}
    </>
  );
}

function RepoFilterNote({ repos, truncated, error }: { repos: RepositorySummaryDto[]; truncated: boolean; error: string | null }) {
  return (
    <>
      <p className="hint">{repos.length} repositories available for filters.</p>
      {truncated ? <p className="warning">Only the first 200 repositories are offered as filters.</p> : null}
      <ErrorText message={error} />
    </>
  );
}

function SymbolSearch({ client, workspaceId, repos }: { client: ApiClient; workspaceId: string; repos: RepositorySummaryDto[] }) {
  const [query, setQuery] = useState("");
  const [repositoryId, setRepositoryId] = useState("");
  const [kind, setKind] = useState("");
  const [language, setLanguage] = useState("");
  const [limit, setLimit] = useState(50);
  const [symbols, setSymbols] = useState<SymbolDto[]>([]);
  const [page, setPage] = useState<Page<SymbolDto> | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function search(cursor: string | null) {
    setLoading(true);
    try {
      const next = await searchSymbolsCall(client, workspaceId, {
        query: query.trim(),
        repositoryId: repositoryId || undefined,
        kind: kind || undefined,
        language: language || undefined,
        limit: clampLimit(limit),
        cursor,
      });
      setPage(next);
      setSymbols((shown) => (cursor === null ? next.items : appendPage(shown, next)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    const problem = requireText(query, "Search text");
    if (problem) {
      setError(problem);
      return;
    }
    setSymbols([]);
    void search(null);
  }

  return (
    <>
      <Section title="Search symbols">
        <form onSubmit={submit}>
          <Field label="Search text">
            <input value={query} onChange={(event) => setQuery(event.target.value)} />
          </Field>
          <RepoSelect repos={repos} value={repositoryId} onChange={setRepositoryId} />
          <Field label="Kind">
            <select value={kind} onChange={(event) => setKind(event.target.value)}>
              <option value="">All kinds</option>
              {SYMBOL_KINDS.map((item) => (
                <option key={item} value={item}>
                  {item}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Language">
            <select value={language} onChange={(event) => setLanguage(event.target.value)}>
              <option value="">All languages</option>
              {SOURCE_LANGUAGES.map((item) => (
                <option key={item} value={item}>
                  {item}
                </option>
              ))}
            </select>
          </Field>
          <LimitSelect value={limit} onChange={setLimit} />
          <button type="submit" disabled={loading}>
            Search
          </button>
        </form>
        <ErrorText message={error} />
        {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>Qualified name</th>
              <th>Kind</th>
              <th>Evidence</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            {symbols.map((symbol) => (
              <tr key={idOf(symbol.id)}>
                <td>{symbol.name}</td>
                <td>{symbol.qualifiedName}</td>
                <td>{symbol.kind}</td>
                <td>
                  <code>
                    {symbol.evidence.path}:{symbol.evidence.startLine}-{symbol.evidence.endLine}
                  </code>
                </td>
                <td>
                  <button type="button" className="secondary" onClick={() => setSelected(idOf(symbol.id))}>
                    Detail
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void search(page?.nextCursor ?? null)} />
      </Section>
      {selected ? <SymbolDetail key={selected} client={client} workspaceId={workspaceId} symbolId={selected} /> : null}
    </>
  );
}

function FileSearch({ client, workspaceId, repos }: { client: ApiClient; workspaceId: string; repos: RepositorySummaryDto[] }) {
  const [query, setQuery] = useState("");
  const [repositoryId, setRepositoryId] = useState("");
  const [language, setLanguage] = useState("");
  const [limit, setLimit] = useState(50);
  const [files, setFiles] = useState<FileDto[]>([]);
  const [page, setPage] = useState<Page<FileDto> | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function search(cursor: string | null) {
    setLoading(true);
    try {
      const next = await findFilesCall(client, workspaceId, {
        query: query.trim(),
        repositoryId: repositoryId || undefined,
        language: language || undefined,
        limit: clampLimit(limit),
        cursor,
      });
      setPage(next);
      setFiles((shown) => (cursor === null ? next.items : appendPage(shown, next)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    const problem = requireText(query, "Path text");
    if (problem) {
      setError(problem);
      return;
    }
    setFiles([]);
    void search(null);
  }

  return (
    <Section title="Find files">
      <form onSubmit={submit}>
        <Field label="Path text">
          <input value={query} onChange={(event) => setQuery(event.target.value)} spellCheck={false} />
        </Field>
        <RepoSelect repos={repos} value={repositoryId} onChange={setRepositoryId} />
        <Field label="Language">
          <select value={language} onChange={(event) => setLanguage(event.target.value)}>
            <option value="">All languages</option>
            {SOURCE_LANGUAGES.map((item) => (
              <option key={item} value={item}>
                {item}
              </option>
            ))}
          </select>
        </Field>
        <LimitSelect value={limit} onChange={setLimit} />
        <button type="submit" disabled={loading}>
          Find
        </button>
      </form>
      <ErrorText message={error} />
      {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
      <table>
        <thead>
          <tr>
            <th>Path</th>
            <th>Language</th>
            <th>Commit</th>
          </tr>
        </thead>
        <tbody>
          {files.map((file) => (
            <tr key={idOf(file.id)}>
              <td>{file.path}</td>
              <td>{file.language}</td>
              <td>
                <code>{file.commitSha.slice(0, 12)}</code>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void search(page?.nextCursor ?? null)} />
    </Section>
  );
}

function SymbolDetail({ client, workspaceId, symbolId }: { client: ApiClient; workspaceId: string; symbolId: string }) {
  const [symbol, setSymbol] = useState<SymbolDetailDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    getSymbolCall(client, workspaceId, symbolId)
      .then((value) => {
        if (!cancelled) {
          setSymbol(value);
          setError(null);
        }
      })
      .catch((failure: unknown) => {
        if (!cancelled) {
          setSymbol(null);
          setError(messageForError(failure));
        }
      });
    return () => {
      cancelled = true;
    };
  }, [client, workspaceId, symbolId]);

  return (
    <>
      <Section title="Symbol detail">
        {symbol ? (
          <dl>
            <dt>Qualified name</dt>
            <dd>{symbol.qualifiedName}</dd>
            <dt>Kind</dt>
            <dd>{symbol.kind}</dd>
            <dt>Signature</dt>
            <dd>
              <code>{symbol.signature ?? "Not recorded"}</code>
            </dd>
            <dt>Accessibility</dt>
            <dd>{symbol.accessibility ?? "Not recorded"}</dd>
            <dt>Origin</dt>
            <dd>{symbol.origin}</dd>
            <dt>Evidence</dt>
            <dd>
              <code>
                {symbol.evidence.path}:{symbol.evidence.startLine}-{symbol.evidence.endLine} at{" "}
                {symbol.evidence.commitSha.slice(0, 12)}
              </code>
            </dd>
          </dl>
        ) : null}
        <ErrorText message={error} />
      </Section>
      <Dependencies client={client} workspaceId={workspaceId} symbolId={symbolId} />
    </>
  );
}

function Dependencies({ client, workspaceId, symbolId }: { client: ApiClient; workspaceId: string; symbolId: string }) {
  const [depth, setDepth] = useState(1);
  const [edges, setEdges] = useState<DependencyEdgeDto[]>([]);
  const [page, setPage] = useState<Page<DependencyEdgeDto> | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function load(cursor: string | null) {
    const problem = validateDepth(depth);
    if (problem) {
      setError(problem);
      return;
    }
    setLoading(true);
    try {
      const next = await getDependenciesCall(client, workspaceId, symbolId, { depth, limit: 50, cursor });
      setPage(next);
      setEdges((shown) => (cursor === null ? next.items : appendPage(shown, next)));
      setError(null);
    } catch (failure) {
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  return (
    <Section title="Dependencies">
      <Field label="Depth (1 to 3)">
        <select value={depth} onChange={(event) => setDepth(Number(event.target.value))}>
          <option value={1}>1</option>
          <option value={2}>2</option>
          <option value={3}>3</option>
        </select>
      </Field>
      <button type="button" onClick={() => { setEdges([]); void load(null); }} disabled={loading}>
        Load dependencies
      </button>
      <ErrorText message={error} />
      {page ? <Warnings truncated={page.truncated} warnings={page.warnings} /> : null}
      <table>
        <thead>
          <tr>
            <th>Depth</th>
            <th>Relationship</th>
            <th>Target</th>
            <th>Origin</th>
            <th>Confidence</th>
            <th>Evidence</th>
          </tr>
        </thead>
        <tbody>
          {edges.map((edge) => (
            <tr key={idOf(edge.id)}>
              <td>{edge.depth}</td>
              <td>{edge.type}</td>
              <td>{edge.targetSymbolId ? idOf(edge.targetSymbolId) : edge.targetExternalKey ?? "Unknown"}</td>
              <td>{edge.origin}</td>
              <td>{edge.confidence}</td>
              <td>
                <code>
                  {edge.evidence.path}:{edge.evidence.startLine}
                </code>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <LoadMore visible={hasMorePages(page)} loading={loading} onClick={() => void load(page?.nextCursor ?? null)} />
    </Section>
  );
}
