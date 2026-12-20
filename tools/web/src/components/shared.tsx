import type { ReactNode } from "react";
import type { RepositorySummaryDto } from "../api/types";
import { WORKSPACE_KEY_REQUIRED_MESSAGE } from "../lib/errors";
import { idOf } from "../lib/ids";

export function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="panel">
      <h2>{title}</h2>
      {children}
    </section>
  );
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="field">
      <span>{label}</span>
      {children}
    </label>
  );
}

export function ErrorText({ message }: { message: string | null }) {
  if (message === null) {
    return null;
  }
  return (
    <p role="alert" className="error">
      {message}
    </p>
  );
}

// Truncation and warnings from the API are always shown, never hidden (AC-7).
export function Warnings({ truncated, warnings }: { truncated: boolean; warnings: readonly string[] }) {
  if (!truncated && warnings.length === 0) {
    return null;
  }
  return (
    <div role="status" className="warning">
      {truncated ? <p>The API truncated this result. Narrow the search or page further.</p> : null}
      {warnings.length > 0 ? (
        <ul>
          {warnings.map((warning, index) => (
            <li key={`${index}-${warning}`}>{warning}</li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

export function LoadMore({ visible, loading, onClick }: { visible: boolean; loading: boolean; onClick: () => void }) {
  if (!visible) {
    return null;
  }
  return (
    <button type="button" className="secondary" disabled={loading} onClick={onClick}>
      {loading ? "Loading..." : "Load more"}
    </button>
  );
}

export function LimitSelect({ value, onChange }: { value: number; onChange: (value: number) => void }) {
  return (
    <Field label="Items per page">
      <select value={value} onChange={(event) => onChange(Number(event.target.value))}>
        <option value={50}>50</option>
        <option value={100}>100</option>
        <option value={200}>200</option>
      </select>
    </Field>
  );
}

export function RepoSelect({
  repos,
  value,
  onChange,
}: {
  repos: RepositorySummaryDto[];
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <Field label="Repository">
      <select value={value} onChange={(event) => onChange(event.target.value)}>
        <option value="">All repositories</option>
        {repos.map((repo) => (
          <option key={idOf(repo.id)} value={idOf(repo.id)}>
            {repo.name}
          </option>
        ))}
      </select>
    </Field>
  );
}

export function NeedsKey({ title }: { title: string }) {
  return (
    <Section title={title}>
      <p className="hint">{WORKSPACE_KEY_REQUIRED_MESSAGE}.</p>
    </Section>
  );
}
