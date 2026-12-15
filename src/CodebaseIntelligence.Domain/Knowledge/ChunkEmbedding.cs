using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class ChunkEmbedding
{
    public required ChunkId ChunkId { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required string ContentHash { get; init; }
    public required string Model { get; init; }
    public required string Embedding { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
