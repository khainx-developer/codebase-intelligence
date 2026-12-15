using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class SourceChunk
{
    public required ChunkId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required ChunkKind Kind { get; init; }
    public SymbolId? SymbolId { get; init; }
    public required FileId FileId { get; init; }
    public required string Path { get; init; }
    public string? Language { get; init; }
    public string? HeadingPath { get; set; }
    public required int PartIndex { get; set; }
    public required int StartLine { get; set; }
    public required int EndLine { get; set; }
    public required string CommitSha { get; init; }
    public required string Text { get; set; }
    public required string ContentHash { get; set; }
    public required int TokenEstimate { get; set; }
    public required long ValidFromVersion { get; set; }
    public long? ValidToVersion { get; set; }
    public required long LastSeenVersion { get; set; }
}
