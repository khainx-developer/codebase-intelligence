using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public interface IKnowledgeIndexStore
{
    Task<IReadOnlyList<RepositoryToIndex>> FindRepositoriesNeedingIndexAsync(CancellationToken ct);

    Task<IReadOnlyList<ChunkableSymbol>> GetChunkableSymbolsAsync(RepositoryId repo, long publishedVersion, CancellationToken ct);

    Task<IReadOnlyList<ChunkableFile>> GetMarkdownFilesAsync(RepositoryId repo, long publishedVersion, CancellationToken ct);

    Task UpsertChunksAsync(RepositoryId repo, long version, IReadOnlyList<SourceChunk> chunks, CancellationToken ct);

    Task<IReadOnlyList<ChunkId>> FindChunksNeedingEmbeddingAsync(RepositoryId repo, string model, CancellationToken ct);

    Task<IReadOnlyList<RepositoryId>> FindRepositoriesNeedingEmbeddingAsync(string model, CancellationToken ct);

    Task<IReadOnlyList<ChunkForEmbedding>> GetChunksForEmbeddingAsync(RepositoryId repo, IReadOnlyList<ChunkId> ids, CancellationToken ct);

    /// <summary>
    /// Writes vectors. A row is written only when its model equals <paramref name="configuredModel"/>; such a write may replace another model's vector.
    /// Rows from any other model are not written. Returns how many rows were skipped for that reason.
    /// </summary>
    Task<int> UpsertEmbeddingsAsync(IReadOnlyList<ChunkEmbeddingWrite> rows, int dimension, string configuredModel, CancellationToken ct);
}
