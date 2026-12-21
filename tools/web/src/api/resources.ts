import type { ApiClient } from "./client";
import { clampLimit } from "../lib/paging";
import type {
  ArchitectureResult,
  ApiKeyDto,
  CreatedApiKeyDto,
  DependencyEdgeDto,
  FileDto,
  IngestionJobDto,
  KnowledgeContextResult,
  Page,
  RepositoryDto,
  RepositorySummaryDto,
  SymbolDetailDto,
  SymbolDto,
  WorkspaceDto,
  JiraSourceDto,
  JiraSourceInput,
} from "./types";

// Every function here maps to one API route. Paths are relative to /api.
export interface PagingInput {
  limit?: number;
  cursor?: string | null;
}

function pageQuery(paging: PagingInput | undefined): { limit: number; cursor: string | undefined } {
  return { limit: clampLimit(paging?.limit), cursor: paging?.cursor ?? undefined };
}

export function createWorkspaceCall(client: ApiClient, name: string): Promise<WorkspaceDto> {
  return client.request<WorkspaceDto>("/workspaces", { method: "POST", body: { name } });
}

// Admin only. It is also the sign-in check: 200 means the admin secret is valid, 401 means it is not.
export function listWorkspacesCall(client: ApiClient, paging?: PagingInput): Promise<Page<WorkspaceDto>> {
  return client.request<Page<WorkspaceDto>>("/workspaces", { query: pageQuery(paging) });
}

export function getWorkspaceCall(client: ApiClient, workspaceId: string): Promise<WorkspaceDto> {
  return client.request<WorkspaceDto>(`/workspaces/${encodeURIComponent(workspaceId)}`);
}

export interface RegisterRepositoryInput {
  name: string;
  location: string;
  defaultBranch: string;
}

export function registerRepositoryCall(
  client: ApiClient,
  workspaceId: string,
  input: RegisterRepositoryInput,
): Promise<RepositoryDto> {
  return client.request<RepositoryDto>(`/workspaces/${encodeURIComponent(workspaceId)}/repositories`, {
    method: "POST",
    body: input,
  });
}

export function listRepositoriesCall(
  client: ApiClient,
  workspaceId: string,
  paging?: PagingInput,
): Promise<Page<RepositorySummaryDto>> {
  return client.request<Page<RepositorySummaryDto>>(
    `/workspaces/${encodeURIComponent(workspaceId)}/repositories`,
    { query: pageQuery(paging) },
  );
}

export function getRepositoryCall(client: ApiClient, workspaceId: string, repositoryId: string): Promise<RepositoryDto> {
  return client.request<RepositoryDto>(
    `/workspaces/${encodeURIComponent(workspaceId)}/repositories/${encodeURIComponent(repositoryId)}`,
  );
}

function ingestionsPath(workspaceId: string, repositoryId: string): string {
  return `/workspaces/${encodeURIComponent(workspaceId)}/repositories/${encodeURIComponent(repositoryId)}/ingestions`;
}

export function enqueueIngestionCall(
  client: ApiClient,
  workspaceId: string,
  repositoryId: string,
  commitSha: string,
): Promise<IngestionJobDto> {
  return client.request<IngestionJobDto>(ingestionsPath(workspaceId, repositoryId), {
    method: "POST",
    body: { commitSha },
  });
}

export function getIngestionJobCall(
  client: ApiClient,
  workspaceId: string,
  repositoryId: string,
  jobId: string,
): Promise<IngestionJobDto> {
  return client.request<IngestionJobDto>(`${ingestionsPath(workspaceId, repositoryId)}/${encodeURIComponent(jobId)}`);
}

export function listIngestionJobsCall(
  client: ApiClient,
  workspaceId: string,
  repositoryId: string,
  paging?: PagingInput,
): Promise<Page<IngestionJobDto>> {
  return client.request<Page<IngestionJobDto>>(ingestionsPath(workspaceId, repositoryId), {
    query: pageQuery(paging),
  });
}

export function createApiKeyCall(
  client: ApiClient,
  workspaceId: string,
  name: string,
  expiresAt: string | null,
): Promise<CreatedApiKeyDto> {
  return client.request<CreatedApiKeyDto>(`/workspaces/${encodeURIComponent(workspaceId)}/api-keys`, {
    method: "POST",
    body: { name, expiresAt },
  });
}

// The list route returns a plain array, not a page.
export function listApiKeysCall(client: ApiClient, workspaceId: string): Promise<ApiKeyDto[]> {
  return client.request<ApiKeyDto[]>(`/workspaces/${encodeURIComponent(workspaceId)}/api-keys`);
}

export function revokeApiKeyCall(client: ApiClient, workspaceId: string, keyId: string): Promise<ApiKeyDto> {
  return client.request<ApiKeyDto>(
    `/workspaces/${encodeURIComponent(workspaceId)}/api-keys/${encodeURIComponent(keyId)}`,
    { method: "DELETE" },
  );
}

export interface SymbolSearchInput extends PagingInput {
  query: string;
  repositoryId?: string;
  kind?: string;
  language?: string;
}

export function searchSymbolsCall(
  client: ApiClient,
  workspaceId: string,
  input: SymbolSearchInput,
): Promise<Page<SymbolDto>> {
  return client.request<Page<SymbolDto>>(`/workspaces/${encodeURIComponent(workspaceId)}/symbols/search`, {
    query: {
      q: input.query,
      repositoryId: input.repositoryId,
      kind: input.kind,
      language: input.language,
      ...pageQuery(input),
    },
  });
}

export interface FileSearchInput extends PagingInput {
  query: string;
  repositoryId?: string;
  language?: string;
}

export function findFilesCall(client: ApiClient, workspaceId: string, input: FileSearchInput): Promise<Page<FileDto>> {
  return client.request<Page<FileDto>>(`/workspaces/${encodeURIComponent(workspaceId)}/files`, {
    query: {
      q: input.query,
      repositoryId: input.repositoryId,
      language: input.language,
      ...pageQuery(input),
    },
  });
}

export function getSymbolCall(client: ApiClient, workspaceId: string, symbolId: string): Promise<SymbolDetailDto> {
  return client.request<SymbolDetailDto>(
    `/workspaces/${encodeURIComponent(workspaceId)}/symbols/${encodeURIComponent(symbolId)}`,
  );
}

export interface DependencyInput extends PagingInput {
  depth: number;
}

export function getDependenciesCall(
  client: ApiClient,
  workspaceId: string,
  symbolId: string,
  input: DependencyInput,
): Promise<Page<DependencyEdgeDto>> {
  return client.request<Page<DependencyEdgeDto>>(
    `/workspaces/${encodeURIComponent(workspaceId)}/symbols/${encodeURIComponent(symbolId)}/dependencies`,
    { query: { depth: input.depth, ...pageQuery(input) } },
  );
}

export function getArchitectureCall(
  client: ApiClient,
  workspaceId: string,
  repositoryId: string | undefined,
  includeProposed: boolean,
): Promise<ArchitectureResult> {
  return client.request<ArchitectureResult>(`/workspaces/${encodeURIComponent(workspaceId)}/knowledge/architecture`, {
    query: { repositoryId, includeProposed },
  });
}

export interface KnowledgeContextInput {
  question: string;
  tokenBudget?: number;
  repositoryId?: string;
  kind?: string;
  language?: string;
  includeProposed: boolean;
}

export function getKnowledgeContextCall(
  client: ApiClient,
  workspaceId: string,
  input: KnowledgeContextInput,
): Promise<KnowledgeContextResult> {
  return client.request<KnowledgeContextResult>(`/workspaces/${encodeURIComponent(workspaceId)}/knowledge/context`, {
    query: {
      question: input.question,
      tokenBudget: input.tokenBudget,
      repositoryId: input.repositoryId,
      kind: input.kind,
      language: input.language,
      includeProposed: input.includeProposed,
    },
  });
}


export function listJiraSourcesCall(client: ApiClient, workspaceId: string): Promise<JiraSourceDto[]> {
  return client.request<JiraSourceDto[]>(`/workspaces/${encodeURIComponent(workspaceId)}/jira-sources`);
}

export function createJiraSourceCall(client: ApiClient, workspaceId: string, input: JiraSourceInput): Promise<JiraSourceDto> {
  return client.request<JiraSourceDto>(`/workspaces/${encodeURIComponent(workspaceId)}/jira-sources`, {
    method: "POST",
    body: input,
  });
}

export function updateJiraSourceCall(
  client: ApiClient,
  workspaceId: string,
  sourceId: string,
  input: JiraSourceInput,
): Promise<JiraSourceDto> {
  return client.request<JiraSourceDto>(
    `/workspaces/${encodeURIComponent(workspaceId)}/jira-sources/${encodeURIComponent(sourceId)}`,
    { method: "PUT", body: input },
  );
}

export function deleteJiraSourceCall(client: ApiClient, workspaceId: string, sourceId: string): Promise<JiraSourceDto> {
  return client.request<JiraSourceDto>(
    `/workspaces/${encodeURIComponent(workspaceId)}/jira-sources/${encodeURIComponent(sourceId)}`,
    { method: "DELETE" },
  );
}
