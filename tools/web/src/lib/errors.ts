import { ApiError } from "../api/client";

// SEC-5: a 401 and a 404 on a workspace route mean different things and get different messages.
export function messageForError(error: unknown): string {
  if (error instanceof ApiError) {
    switch (error.status) {
      case 401:
        return "The key is missing, invalid, revoked or expired. Enter a valid key for this workspace.";
      case 404:
        return "Not found. The workspace or item is unknown, or the key belongs to another workspace.";
      case 400:
      case 409:
        return error.detail ?? `The API refused the request (HTTP ${error.status}).`;
      default:
        return `The API request failed (HTTP ${error.status}).`;
    }
  }
  if (error instanceof Error && error.name === "AbortError") {
    return "The request was cancelled.";
  }
  return "The API could not be reached. Check that the API is running.";
}

// Shown by every screen that calls a workspace route, which an admin secret cannot (the admin creates a key first).
export const WORKSPACE_KEY_REQUIRED_MESSAGE = "Create a workspace key in API keys to use this";

// Admin routes (SEC-1) are refused with the admin secret in mind, not a workspace key.
export function messageForAdminError(error: unknown): string {
  if (error instanceof ApiError && error.status === 401) {
    return "The admin secret is missing or not valid. Sign in again with the admin secret.";
  }
  return messageForError(error);
}
