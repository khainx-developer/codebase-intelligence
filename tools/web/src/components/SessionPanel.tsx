import { Field, Section } from "./shared";

// SEC-2: the admin secret lives in this React state only. SEC-3 is applied as the client
// module already documents: workspace keys are kept in memory too, never in browser storage.
export interface Session {
  adminSecret: string;
  workspaceKey: string;
  workspaceId: string;
}

export const EMPTY_SESSION: Session = { adminSecret: "", workspaceKey: "", workspaceId: "" };

export function SessionPanel({ session, onChange }: { session: Session; onChange: (next: Session) => void }) {
  return (
    <Section title="Session">
      <p className="hint">
        Keys stay in memory for this page only. Reloading the page or closing the tab clears them.
      </p>
      <Field label="Admin secret">
        <input
          type="password"
          autoComplete="off"
          value={session.adminSecret}
          onChange={(event) => onChange({ ...session, adminSecret: event.target.value })}
        />
      </Field>
      <Field label="Workspace ID">
        <input
          type="text"
          autoComplete="off"
          value={session.workspaceId}
          onChange={(event) => onChange({ ...session, workspaceId: event.target.value.trim() })}
        />
      </Field>
      <Field label="Workspace key">
        <input
          type="password"
          autoComplete="off"
          value={session.workspaceKey}
          onChange={(event) => onChange({ ...session, workspaceKey: event.target.value })}
        />
      </Field>
      <button
        type="button"
        className="secondary"
        onClick={() => onChange({ ...session, adminSecret: "", workspaceKey: "" })}
      >
        Forget keys
      </button>
    </Section>
  );
}
