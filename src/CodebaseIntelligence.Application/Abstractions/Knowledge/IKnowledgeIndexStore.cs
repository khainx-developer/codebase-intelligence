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

    Task UpsertEmbeddingsAsync(IReadOnlyList<ChunkEmbeddingWrite> rows, int dimension, CancellationToken ct);
}
