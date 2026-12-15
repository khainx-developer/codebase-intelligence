using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public interface IChunkSearchStore
{
    Task<IReadOnlyList<ChunkHit>> SearchFtsAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string orQuery,
        int limit,
        CancellationToken ct);

    Task<IReadOnlyList<ChunkHit>> SearchVectorAsync(
        WorkspaceId ws,
        ChunkScope scope,
        float[] query,
        string model,
        double minSimilarity,
        int limit,
        CancellationToken ct);
}
