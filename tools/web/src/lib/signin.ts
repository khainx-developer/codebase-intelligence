import { ApiError } from "../api/client";
import { messageForError } from "./errors";

export type SignInResult =
  | { kind: "signed-in" }
  | { kind: "rejected"; message: string }
  | { kind: "failed"; message: string };

export const INVALID_SECRET_MESSAGE = "Admin secret is not valid.";

// GET /workspaces is the sign-in check. A 401 means the secret is wrong. A workspace key is refused with a
// 404, the same as every other admin route, so say what was probably entered instead of "not found".
export function signInResultFor(error: unknown | null): SignInResult {
  if (error === null) {
    return { kind: "signed-in" };
  }
  if (error instanceof ApiError && error.status === 401) {
    return { kind: "rejected", message: INVALID_SECRET_MESSAGE };
  }
  if (error instanceof ApiError && error.status === 404) {
    return { kind: "rejected", message: "This looks like a workspace key. Sign in with the admin secret." };
  }
  return { kind: "failed", message: messageForError(error) };
}
