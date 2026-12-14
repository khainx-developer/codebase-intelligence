using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Query;

public sealed record PageRequest(int? Limit, string? Cursor);

public static class PageLimits
{
    public const int Default = 50;
    public const int Max = 200;
    public const int MaxDepth = 3;
    public const int DefaultDepth = 1;
    public const int MaxEdges = 500;
}

public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor, bool Truncated, IReadOnlyList<string> Warnings);

public sealed record EvidenceDto(
    RepositoryId RepositoryId,
    FileId? FileId,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine);

public sealed record SymbolDto(
    SymbolId Id,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    SourceLanguage Language,
    RepositoryId RepositoryId,
    EvidenceDto Evidence);

public sealed record SymbolDetailDto(
    SymbolId Id,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    SourceLanguage Language,
    RepositoryId RepositoryId,
    EvidenceDto Evidence,
    string? Signature,
    string? Accessibility,
    SymbolId? ParentId,
    Origin Origin,
    string ExtractionMethod,
    string AnalyzerVersion);

public sealed record FileDto(FileId Id, RepositoryId RepositoryId, string Path, SourceLanguage Language, string CommitSha);

public sealed record DependencyEdgeDto(
    RelationshipId Id,
    int Depth,
    SymbolId SourceId,
    RelationshipType Type,
    SymbolId? TargetSymbolId,
    string? TargetExternalKey,
    Origin Origin,
    Confidence Confidence,
    EvidenceDto Evidence,
    string ExtractionMethod,
    string AnalyzerVersion);

public sealed record SymbolFilter(RepositoryId? Repository, SymbolKind? Kind, SourceLanguage? Language);

public sealed record FileFilter(RepositoryId? Repository, SourceLanguage? Language);

public interface IKnowledgeQueryService
{
    Task<ServiceResult<Page<SymbolDto>>> FindSymbolsAsync(
        WorkspaceId ws,
        string? name,
        string? qualifiedName,
        SymbolFilter filter,
        PageRequest page,
        CancellationToken ct);

    Task<ServiceResult<Page<SymbolDto>>> SearchSymbolsAsync(
        WorkspaceId ws,
        string query,
        SymbolFilter filter,
        PageRequest page,
        CancellationToken ct);

    Task<ServiceResult<Page<FileDto>>> FindFilesAsync(
        WorkspaceId ws,
        string? query,
        FileFilter filter,
        PageRequest page,
        CancellationToken ct);

    Task<ServiceResult<SymbolDetailDto>> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct);

    Task<ServiceResult<Page<DependencyEdgeDto>>> GetDependenciesAsync(
        WorkspaceId ws,
        SymbolId id,
        int? depth,
        PageRequest page,
        CancellationToken ct);
}
