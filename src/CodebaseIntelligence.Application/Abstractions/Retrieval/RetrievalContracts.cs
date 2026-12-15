using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public sealed record ChunkScope(RepositoryId? Repository, string? Kind, string? Language);

public sealed record ChunkHit(
    ChunkId Id,
    SymbolId? SymbolId,
    RepositoryId RepositoryId,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    string Snippet,
    long KnowledgeVersion,
    float Rank);

public sealed record SymbolHit(
    SymbolId Id,
    RepositoryId RepositoryId,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    long KnowledgeVersion,
    float Rank);

public sealed record GraphNeighbour(
    SymbolId SymbolId,
    RepositoryId RepositoryId,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    long KnowledgeVersion,
    RelationshipType RelationshipType,
    string Direction,
    int Depth);

public sealed record RankedKey(string Key, int Rank);

public sealed record FusedHit(
    string Key,
    float Score,
    SymbolId? SymbolId,
    ChunkId? ChunkId,
    string Title,
    string Snippet,
    EvidenceRef Evidence,
    long KnowledgeVersion,
    IReadOnlyList<string> Strategies,
    string? GraphRelation);

public sealed record ContextGap(string Code, string Message);

public sealed record ContextItem(
    string Title,
    string Snippet,
    EvidenceRef Evidence,
    long KnowledgeVersion,
    IReadOnlyList<string> Strategies,
    string? GraphRelation);

public sealed record InferredItem(
    string Title,
    string Summary,
    EvidenceRef Evidence,
    long KnowledgeVersion,
    Origin Origin,
    InterpretationStatus Status,
    string Model,
    InterpretationSubjectKind SubjectKind,
    SymbolId? SubjectSymbolId);

public sealed record KnowledgeContextRequest(
    string Question,
    int? TokenBudget,
    RepositoryId? Repository,
    string? Kind,
    string? Language,
    bool IncludeProposed);

public sealed record KnowledgeContextResult(
    IReadOnlyList<ContextItem> Facts,
    IReadOnlyList<InferredItem> Inferred,
    IReadOnlyList<ContextGap> Gaps,
    IReadOnlyList<string> Warnings,
    bool Truncated,
    int EstimatedTokens);

public sealed record ModuleInfo(
    SymbolId Id,
    string Name,
    string QualifiedName,
    RepositoryId RepositoryId,
    string? Summary,
    InterpretationStatus? SummaryStatus,
    string? SummaryModel);

public sealed record ModuleEdge(
    SymbolId FromId,
    SymbolId ToId,
    RelationshipType Type);

public sealed record ArchitectureRequest(RepositoryId? Repository, bool IncludeProposed);

public sealed record ArchitectureResult(
    IReadOnlyList<ModuleInfo> Modules,
    IReadOnlyList<ModuleEdge> Edges,
    IReadOnlyList<ContextGap> Gaps,
    IReadOnlyList<string> Warnings,
    bool Truncated);
