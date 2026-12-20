import type { WorkspaceDto } from "../api/types";
import { idOf } from "./ids";

// Appends the next page, skipping a workspace that was already shown. A workspace created while the list
// is open can shift the keyset, so the same row must not appear twice.
export function mergeWorkspacePage(shown: WorkspaceDto[], pageItems: WorkspaceDto[]): WorkspaceDto[] {
  const seen = new Set(shown.map((workspace) => idOf(workspace.id)));
  return [...shown, ...pageItems.filter((workspace) => !seen.has(idOf(workspace.id)))];
}

// Search covers only the pages already loaded; it never calls the API.
export function filterWorkspacesByName(workspaces: WorkspaceDto[], query: string): WorkspaceDto[] {
  const needle = query.trim().toLowerCase();
  return needle === "" ? workspaces : workspaces.filter((workspace) => workspace.name.toLowerCase().includes(needle));
}
