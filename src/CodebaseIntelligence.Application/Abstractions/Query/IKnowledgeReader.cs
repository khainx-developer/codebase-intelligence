using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Query;

public sealed record SymbolSortKey(SymbolId Id);

public sealed record RankKey(float Rank, SymbolId Id);

public sealed record FileSortKey(FileId Id);

public sealed record SymbolRow(
    SymbolId Id,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    SourceLanguage Language,
    RepositoryId RepositoryId,
    FileId FileId,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine);

public sealed record RankedSymbolRow(SymbolRow Row, float Rank);

public sealed record FileRow(FileId Id, RepositoryId RepositoryId, string Path, SourceLanguage Language, string CommitSha);

public sealed record SymbolDetailRow(
    SymbolId Id,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    SourceLanguage Language,
    RepositoryId RepositoryId,
    FileId FileId,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    string? Signature,
    string? Accessibility,
    SymbolId? ParentId,
    string ExtractionMethod,
    string AnalyzerVersion);

public sealed record EdgeRow(
    RelationshipId Id,
    SymbolId SourceId,
    RepositoryId RepositoryId,
    RelationshipType Type,
    SymbolId? TargetSymbolId,
    string? TargetExternalKey,
    Origin Origin,
    Confidence Confidence,
    FileId? EvidenceFileId,
    string EvidencePath,
    string CommitSha,
    int StartLine,
    int EndLine,
    string ExtractionMethod,
    string AnalyzerVersion);

public interface IKnowledgeReader
{
    Task<IReadOnlyList<SymbolRow>> FindByNameAsync(
        WorkspaceId ws,
        string? name,
        string? qualifiedName,
        SymbolFilter filter,
        SymbolSortKey? after,
        int take,
        CancellationToken ct);

    Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(
        WorkspaceId ws,
        string tsQuery,
        SymbolFilter filter,
        RankKey? after,
        int take,
        CancellationToken ct);

    Task<IReadOnlyList<FileRow>> FindFilesAsync(
        WorkspaceId ws,
        string? tsQuery,
        FileFilter filter,
        FileSortKey? after,
        int take,
        CancellationToken ct);

    Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct);

    Task<IReadOnlyList<SymbolHit>> FindExactAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string identifier,
        int limit,
        CancellationToken ct);

    Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string orQuery,
        int limit,
        CancellationToken ct);
}

public interface IRelationshipReader
{
    Task<IReadOnlyList<EdgeRow>> OutgoingAsync(
        WorkspaceId ws,
        IReadOnlyCollection<SymbolId> sources,
        int take,
        CancellationToken ct);
}
