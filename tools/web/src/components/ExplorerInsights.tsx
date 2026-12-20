import { useState, type FormEvent } from "react";
import type { ApiClient } from "../api/client";
import { getArchitectureCall, getKnowledgeContextCall } from "../api/resources";
import { SOURCE_LANGUAGES, type ArchitectureResult, type KnowledgeContextResult, type RepositorySummaryDto } from "../api/types";
import { messageForError } from "../lib/errors";
import { idOf } from "../lib/ids";
import { parseOptionalInt, requireText } from "../lib/validation";
import { ErrorText, Field, RepoSelect, Section, Warnings } from "./shared";

export function ArchitecturePanel({
  client,
  workspaceId,
  repos,
}: {
  client: ApiClient;
  workspaceId: string;
  repos: RepositorySummaryDto[];
}) {
  const [repositoryId, setRepositoryId] = useState("");
  const [includeProposed, setIncludeProposed] = useState(false);
  const [result, setResult] = useState<ArchitectureResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function load() {
    setLoading(true);
    try {
      setResult(await getArchitectureCall(client, workspaceId, repositoryId || undefined, includeProposed));
      setError(null);
    } catch (failure) {
      setResult(null);
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  const names = new Map<string, string>();
  for (const module of result?.modules ?? []) {
    names.set(idOf(module.id), module.qualifiedName);
  }
  const nameOf = (id: string) => names.get(id) ?? id;

  return (
    <Section title="Architecture">
      <RepoSelect repos={repos} value={repositoryId} onChange={setRepositoryId} />
      <label className="check">
        <input type="checkbox" checked={includeProposed} onChange={(event) => setIncludeProposed(event.target.checked)} />
        <span>Include proposed summaries (not yet accepted)</span>
      </label>
      <button type="button" onClick={() => void load()} disabled={loading}>
        Show architecture
      </button>
      <ErrorText message={error} />
      {result ? (
        <>
          <Warnings truncated={result.truncated} warnings={result.warnings} />
          <h3>Modules</h3>
          <table>
            <thead>
              <tr>
                <th>Module</th>
                <th>Summary</th>
              </tr>
            </thead>
            <tbody>
              {result.modules.map((module) => (
                <tr key={idOf(module.id)}>
                  <td>{module.qualifiedName}</td>
                  <td>
                    {module.summary ? (
                      <>
                        {module.summary}{" "}
                        <em>
                          (AI-inferred, {module.summaryStatus ?? "unknown"}, {module.summaryModel ?? "unknown model"})
                        </em>
                      </>
                    ) : (
                      "No summary"
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <h3>Edges</h3>
          <ul>
            {result.edges.map((edge) => (
              <li key={`${idOf(edge.fromId)}-${idOf(edge.toId)}-${edge.type}`}>
                {nameOf(idOf(edge.fromId))} <strong>{edge.type}</strong> {nameOf(idOf(edge.toId))}
              </li>
            ))}
          </ul>
          <Gaps gaps={result.gaps} />
        </>
      ) : null}
    </Section>
  );
}

function Gaps({ gaps }: { gaps: Array<{ code: string; message: string }> }) {
  if (gaps.length === 0) {
    return null;
  }
  return (
    <div className="warning">
      <h3>Gaps</h3>
      <ul>
        {gaps.map((gap) => (
          <li key={gap.code}>
            <code>{gap.code}</code>: {gap.message}
          </li>
        ))}
      </ul>
    </div>
  );
}

export function ContextPanel({
  client,
  workspaceId,
  repos,
}: {
  client: ApiClient;
  workspaceId: string;
  repos: RepositorySummaryDto[];
}) {
  const [question, setQuestion] = useState("");
  const [tokenBudget, setTokenBudget] = useState("");
  const [repositoryId, setRepositoryId] = useState("");
  const [kind, setKind] = useState("");
  const [language, setLanguage] = useState("");
  const [includeProposed, setIncludeProposed] = useState(false);
  const [result, setResult] = useState<KnowledgeContextResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    const problem = requireText(question, "Question");
    const budget = parseOptionalInt(tokenBudget);
    if (problem) {
      setError(problem);
      return;
    }
    if (budget !== undefined && (Number.isNaN(budget) || budget <= 0)) {
      setError("Token budget must be a whole number above 0.");
      return;
    }
    setLoading(true);
    try {
      setResult(
        await getKnowledgeContextCall(client, workspaceId, {
          question: question.trim(),
          tokenBudget: budget,
          repositoryId: repositoryId || undefined,
          kind: kind.trim() || undefined,
          language: language || undefined,
          includeProposed,
        }),
      );
      setError(null);
    } catch (failure) {
      setResult(null);
      setError(messageForError(failure));
    } finally {
      setLoading(false);
    }
  }

  return (
    <>
      <Section title="Knowledge context">
        <form onSubmit={submit}>
          <Field label="Question">
            <input value={question} onChange={(event) => setQuestion(event.target.value)} />
          </Field>
          <Field label="Token budget (optional)">
            <input inputMode="numeric" value={tokenBudget} onChange={(event) => setTokenBudget(event.target.value)} />
          </Field>
          <RepoSelect repos={repos} value={repositoryId} onChange={setRepositoryId} />
          <Field label="Kind (optional)">
            <input value={kind} onChange={(event) => setKind(event.target.value)} />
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
          <label className="check">
            <input type="checkbox" checked={includeProposed} onChange={(event) => setIncludeProposed(event.target.checked)} />
            <span>Include proposed summaries (not yet accepted)</span>
          </label>
          <button type="submit" disabled={loading}>
            Ask
          </button>
        </form>
        <ErrorText message={error} />
      </Section>

      {result ? (
        <Section title="Facts (from extracted code and sources)">
          <Warnings truncated={result.truncated} warnings={result.warnings} />
          <ul>
            {result.facts.map((item, index) => (
              <li key={`fact-${index}`}>
                <strong>{item.title}</strong>
                <pre>{item.snippet}</pre>
                <code>
                  {item.evidence.path}:{item.evidence.startLine}-{item.evidence.endLine} at{" "}
                  {item.evidence.commitSha.slice(0, 12)}
                </code>
              </li>
            ))}
          </ul>
          {result.facts.length === 0 ? <p className="hint">No facts matched.</p> : null}
          <p className="hint">Estimated tokens: {result.estimatedTokens}</p>
        </Section>
      ) : null}
      {result ? (
        <Section title="Inferred (AI-generated, labelled)">
          <ul>
            {result.inferred.map((item, index) => (
              <li key={`inferred-${index}`}>
                <strong>{item.title}</strong> ({item.origin}, {item.status}, model {item.model}): {item.summary}
              </li>
            ))}
          </ul>
          {result.inferred.length === 0 ? <p className="hint">No inferred items.</p> : null}
        </Section>
      ) : null}
      {result && result.gaps.length > 0 ? (
        <Section title="Gaps">
          <ul>
            {result.gaps.map((gap) => (
              <li key={gap.code}>
                <code>{gap.code}</code>: {gap.message}
              </li>
            ))}
          </ul>
        </Section>
      ) : null}
    </>
  );
}
