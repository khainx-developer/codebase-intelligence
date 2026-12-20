import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, createApiClient } from "./client";

afterEach(() => {
  vi.unstubAllGlobals();
});

function stubFetch(status: number, body: unknown = {}) {
  const fetchMock = vi.fn(async () =>
    status === 204
      ? new Response(null, { status })
      : new Response(JSON.stringify(body), {
          status,
          headers: { "Content-Type": "application/json" },
        }),
  );
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

describe("createApiClient", () => {
  it("prefixes paths with /api, sends the Bearer header, and never persists the key", async () => {
    const setItem = vi.fn();
    vi.stubGlobal("localStorage", { setItem, getItem: vi.fn(), removeItem: vi.fn() });
    vi.stubGlobal("sessionStorage", { setItem, getItem: vi.fn(), removeItem: vi.fn() });
    const fetchMock = stubFetch(200, { items: [] });

    const client = createApiClient({ getApiKey: () => "test-key-123" });
    await client.request("/workspaces/ws-1/repositories", { query: { limit: 200, cursor: undefined } });

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe("/api/workspaces/ws-1/repositories?limit=200");
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer test-key-123");
    expect(setItem).not.toHaveBeenCalled();
  });

  it("reports 401 and 404 as errors with different statuses", async () => {
    const client = createApiClient({ getApiKey: () => "k" });

    stubFetch(401);
    const unauthorized = await client.request("/workspaces/ws-1").catch((error: unknown) => error);
    expect(unauthorized).toBeInstanceOf(ApiError);
    expect((unauthorized as ApiError).status).toBe(401);

    stubFetch(404);
    const notFound = await client.request("/workspaces/ws-1").catch((error: unknown) => error);
    expect(notFound).toBeInstanceOf(ApiError);
    expect((notFound as ApiError).status).toBe(404);
    expect((unauthorized as ApiError).message).not.toContain("k");
  });
});
