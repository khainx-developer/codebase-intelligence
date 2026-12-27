using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public sealed record RepositoryToIndex(WorkspaceId WorkspaceId, RepositoryId RepositoryId, long PublishedVersion, string CommitSha);

public sealed record ChunkableSymbol(
    SymbolId Id,
    SymbolKind Kind,
    string Name,
    string QualifiedName,
    FileId FileId,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    string? ArtifactSha256,
    SourceLanguage Language = SourceLanguage.Unknown);

public sealed record ChunkableFile(
    FileId Id,
    string Path,
    string CommitSha,
    string? ArtifactSha256,
    SourceLanguage Language);

public sealed record ChunkForEmbedding(
    ChunkId ChunkId,
    WorkspaceId WorkspaceId,
    RepositoryId RepositoryId,
    string Text,
    string ContentHash);

public sealed record ChunkEmbeddingWrite(
    ChunkId ChunkId,
    WorkspaceId WorkspaceId,
    RepositoryId RepositoryId,
    string ContentHash,
    string Model,
    float[] Vector);

public sealed class EmbeddingUnavailableException : Exception
{
    public EmbeddingUnavailableException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
