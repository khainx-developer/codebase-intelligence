import { describe, expect, it, vi } from "vitest";
import type { ApiClient, RequestOptions } from "./client";
import { listRepositoriesCall, listIngestionJobsCall, listWorkspacesCall, searchSymbolsCall, getDependenciesCall } from "./resources";

function fakeClient() {
  const request = vi.fn(async (_path: string, _options?: RequestOptions) => ({ items: [], nextCursor: null, truncated: false, warnings: [] }));
  const client: ApiClient = { request: request as unknown as ApiClient["request"] };
  return { client, request };
}

describe("typed API calls", () => {
  it("never asks for more than 200 repositories or jobs in one request (NFR-3)", async () => {
    const { client, request } = fakeClient();
    await listRepositoriesCall(client, "ws-1", { limit: 5000 });
    await listIngestionJobsCall(client, "ws-1", "repo-1", { limit: 5000, cursor: "next" });

    expect(request.mock.calls[0]?.[1]?.query).toEqual({ limit: 200, cursor: undefined });
    expect(request.mock.calls[1]?.[1]?.query).toEqual({ limit: 200, cursor: "next" });
  });

  it("sends the symbol search text and the 200 limit, leaving unset filters out", async () => {
    const { client, request } = fakeClient();
    await searchSymbolsCall(client, "ws-1", { query: "Order", limit: 999 });

    expect(request.mock.calls[0]?.[0]).toBe("/workspaces/ws-1/symbols/search");
    expect(request.mock.calls[0]?.[1]?.query).toEqual({
      q: "Order",
      repositoryId: undefined,
      kind: undefined,
      language: undefined,
      limit: 200,
      cursor: undefined,
    });
  });

  it("passes the dependency depth through", async () => {
    const { client, request } = fakeClient();
    await getDependenciesCall(client, "ws-1", "sym-1", { depth: 3 });
    expect(request.mock.calls[0]?.[1]?.query).toMatchObject({ depth: 3 });
  });

  it("lists workspaces from /workspaces and never asks for more than 200 (NFR-3)", async () => {
    const { client, request } = fakeClient();
    await listWorkspacesCall(client, { limit: 900, cursor: "c" });

    expect(request.mock.calls[0]?.[0]).toBe("/workspaces");
    expect(request.mock.calls[0]?.[1]?.query).toEqual({ limit: 200, cursor: "c" });
  });
});
