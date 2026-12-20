import { Section } from "./shared";

// SEC-2, SEC-3: both secrets live in React state only. Nothing is written to browser storage.
export interface Session {
  adminSecret: string;
  workspaceKey: string;
}

export const EMPTY_SESSION: Session = { adminSecret: "", workspaceKey: "" };

export function SignInPanel({
  secret,
  busy,
  error,
  onSecret,
  onSubmit,
}: {
  secret: string;
  busy: boolean;
  error: string | null;
  onSecret: (value: string) => void;
  onSubmit: () => void;
}) {
  return (
    <div className="signin">
      <Section title="Codebase Intelligence admin">
        <form
          onSubmit={(event) => {
            event.preventDefault();
            onSubmit();
          }}
        >
          <label className="field">
            <span>Admin secret</span>
            <input
              type="password"
              autoComplete="off"
              autoFocus
              value={secret}
              onChange={(event) => onSecret(event.target.value)}
            />
          </label>
          <button type="submit" disabled={busy || secret.trim() === ""}>
            {busy ? "Signing in..." : "Sign in"}
          </button>
        </form>
        {error ? (
          <p role="alert" className="error">
            {error}
          </p>
        ) : null}
        <p className="hint">The secret stays in memory for this page only. Reloading the page signs you out.</p>
      </Section>
    </div>
  );
}
