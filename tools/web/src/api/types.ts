import type { ApiId } from "../lib/ids";

export type { ApiId };

export interface WorkspaceDto {
  id: ApiId;
  name: string;
  createdAt: string;
}

export interface RepositoryDto {
  id: ApiId;
  workspaceId: ApiId;
  name: string;
  location: string;
  defaultBranch: string;
  lastIndexedCommit: string | null;
  createdAt: string;
}

export interface RepositorySummaryDto {
  id: ApiId;
  name: string;
  defaultBranch: string;
  lastIndexedCommit: string | null;
}

export type IngestionJobStatus = "Queued" | "Running" | "Succeeded" | "Failed";

export interface IngestionJobDto {
  id: ApiId;
  repositoryId: ApiId;
  status: IngestionJobStatus;
  phase: string;
  targetCommitSha: string;
  attempts: number;
  nextAttemptAt: string | null;
  error: string | null;
  createdAt: string;
  completedAt: string | null;
}

export interface ApiKeyDto {
  id: ApiId;
  workspaceId: ApiId;
  name: string;
  prefix: string;
  createdAt: string;
  expiresAt: string | null;
  revokedAt: string | null;
}

// Only returned once, by the create call. The secret is never kept after the display.
export interface CreatedApiKeyDto extends ApiKeyDto {
  secret: string;
}

export interface Page<T> {
  items: T[];
  nextCursor: string | null;
  truncated: boolean;
  warnings: string[];
}

export const SYMBOL_KINDS = [
  "Project", "Module", "Namespace", "Class", "Interface", "Struct", "Enum", "Record",
  "Function", "Method", "Constructor", "Property", "Field", "Parameter", "Endpoint", "Test", "Package",
] as const;

export const SOURCE_LANGUAGES = ["CSharp", "TypeScript", "JavaScript", "Markdown", "Json", "Xml", "Yaml"] as const;

export interface EvidenceDto {
  repositoryId: ApiId;
  fileId: ApiId | null;
  path: string;
  commitSha: string;
  startLine: number;
  endLine: number;
}

export interface SymbolDto {
  id: ApiId;
  name: string;
  qualifiedName: string;
  kind: string;
  language: string;
  repositoryId: ApiId;
  evidence: EvidenceDto;
}

export interface SymbolDetailDto extends SymbolDto {
  signature: string | null;
  accessibility: string | null;
  parentId: ApiId | null;
  origin: string;
  extractionMethod: string;
  analyzerVersion: string;
}

export interface DependencyEdgeDto {
  id: ApiId;
  depth: number;
  sourceId: ApiId;
  type: string;
  targetSymbolId: ApiId | null;
  targetExternalKey: string | null;
  origin: string;
  confidence: string;
  evidence: EvidenceDto;
  extractionMethod: string;
  analyzerVersion: string;
}

export interface FileDto {
  id: ApiId;
  repositoryId: ApiId;
  path: string;
  language: string;
  commitSha: string;
}

export interface ModuleInfo {
  id: ApiId;
  name: string;
  qualifiedName: string;
  repositoryId: ApiId;
  summary: string | null;
  summaryStatus: string | null;
  summaryModel: string | null;
}

export interface ModuleEdge {
  fromId: ApiId;
  toId: ApiId;
  type: string;
}

export interface ContextGap {
  code: string;
  message: string;
}

export interface ArchitectureResult {
  modules: ModuleInfo[];
  edges: ModuleEdge[];
  gaps: ContextGap[];
  warnings: string[];
  truncated: boolean;
}

export interface DomainEvidenceRef {
  repository: ApiId;
  commitSha: string;
  path: string;
  startLine: number;
  endLine: number;
}

export interface ContextItem {
  title: string;
  snippet: string;
  evidence: DomainEvidenceRef;
  knowledgeVersion: number;
  strategies: string[];
  graphRelation: string | null;
}

export interface InferredItem {
  title: string;
  summary: string;
  evidence: DomainEvidenceRef;
  knowledgeVersion: number;
  origin: string;
  status: string;
  model: string;
  subjectKind: string;
  subjectSymbolId: ApiId | null;
}

export interface KnowledgeContextResult {
  facts: ContextItem[];
  inferred: InferredItem[];
  gaps: ContextGap[];
  warnings: string[];
  truncated: boolean;
  estimatedTokens: number;
}

/** A Jira source as the API shows it. The token is never returned; tokenSet says only whether one is stored (ADR 0035). */
export interface JiraSourceDto {
  id: ApiId;
  workspaceId: ApiId;
  siteUrl: string;
  email: string;
  projectKey: string;
  acceptanceCriteriaFieldId: string;
  enabled: boolean;
  tokenSet: boolean;
  updatedAt: string;
}

/** apiToken is required on create. On update, leave it empty to keep the stored token. */
export interface JiraSourceInput {
  siteUrl: string;
  email: string;
  projectKey: string;
  acceptanceCriteriaFieldId: string;
  enabled: boolean;
  apiToken?: string;
}
