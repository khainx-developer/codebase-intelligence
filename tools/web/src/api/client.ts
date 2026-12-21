export class ApiError extends Error {
  readonly status: number;
  // The API's own error text (for example a refused registration). Never a secret.
  readonly detail: string | undefined;

  constructor(status: number, detail?: string) {
    super(`Request failed with HTTP ${status}`);
    this.name = "ApiError";
    this.status = status;
    this.detail = detail;
  }
}

export interface ApiClientOptions {
  // Defaults to "/api", which the dev-server proxy forwards to the API.
  baseUrl?: string;
  // The caller owns the key. It is held in memory only (SEC-3): this module
  // never writes it to localStorage, sessionStorage or cookies.
  getApiKey: () => string;
}

export type QueryParams = Record<string, string | number | boolean | undefined>;

export interface RequestOptions {
  method?: "GET" | "POST" | "PUT" | "DELETE";
  query?: QueryParams;
  body?: unknown;
  signal?: AbortSignal;
}

export interface ApiClient {
  request<T>(path: string, options?: RequestOptions): Promise<T>;
}

export function createApiClient(options: ApiClientOptions): ApiClient {
  const baseUrl = options.baseUrl ?? "/api";

  return {
    async request<T>(path: string, request: RequestOptions = {}): Promise<T> {
      const url = buildUrl(baseUrl, path, request.query);
      const headers: Record<string, string> = {
        Authorization: `Bearer ${options.getApiKey()}`,
        Accept: "application/json",
      };
      const init: RequestInit = {
        method: request.method ?? "GET",
        headers,
        signal: request.signal,
      };
      if (request.body !== undefined) {
        headers["Content-Type"] = "application/json";
        init.body = JSON.stringify(request.body);
      }

      const response = await fetch(url, init);
      if (!response.ok) {
        throw new ApiError(response.status, await readErrorText(response));
      }
      if (response.status === 204) {
        return undefined as T;
      }
      return (await response.json()) as T;
    },
  };
}

async function readErrorText(response: Response): Promise<string | undefined> {
  if (response.status !== 400 && response.status !== 409) {
    return undefined;
  }
  try {
    const body = (await response.json()) as { error?: unknown };
    return typeof body.error === "string" ? body.error : undefined;
  } catch {
    return undefined;
  }
}

function buildUrl(baseUrl: string, path: string, query?: QueryParams): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== undefined) {
      search.set(key, String(value));
    }
  }
  const suffix = search.toString();
  return `${baseUrl}${path}${suffix ? `?${suffix}` : ""}`;
}
