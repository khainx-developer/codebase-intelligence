using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class ChunkEmbeddingService(
    IKnowledgeIndexStore store,
    IEmbeddingProvider provider,
    IOptions<EmbeddingOptions> options,
    ILogger<ChunkEmbeddingService> logger)
{
    public async Task<int> EmbedMissingAsync(RepositoryId repositoryId, CancellationToken ct)
    {
        var model = provider.Model;
        // Embedding:Tei:Model is the configured model Worker and API validate; without it (hashing-only setup) the active provider is the only model.
        var configuredModel = options.Value.Tei.Model ?? model;
        var batchSize = options.Value.Tei.BatchSize;
        var pending = await store.FindChunksNeedingEmbeddingAsync(repositoryId, model, ct);
        var written = 0;
        var skipped = 0;
        // Each batch commits on its own, so an interrupted run keeps finished batches and a rerun only sees what is still missing.
        foreach (var ids in pending.Chunk(batchSize))
        {
            // TEI rejects a whole batch that holds an empty input, so blank chunks must never reach the provider.
            var chunks = (await store.GetChunksForEmbeddingAsync(repositoryId, ids, ct))
                .Where(c => !string.IsNullOrWhiteSpace(c.Text))
                .ToList();
            if (chunks.Count == 0)
            {
                continue;
            }

            var vectors = await provider.EmbedAsync(chunks.Select(c => c.Text).ToList(), ct);
            var writes = chunks
                .Select((c, i) => new ChunkEmbeddingWrite(c.ChunkId, c.WorkspaceId, c.RepositoryId, c.ContentHash, provider.Model, vectors[i]))
                .ToList();
            var batchSkipped = await store.UpsertEmbeddingsAsync(writes, provider.Dimension, configuredModel, ct);
            skipped += batchSkipped;
            written += writes.Count - batchSkipped;
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Embedded {Count} chunks for repository {RepositoryId} with model {Model}", written, repositoryId, model);
        }

        if (skipped > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Skipped {SkippedCount} chunk embeddings for repository {RepositoryId}: writer model {WriterModel} is not configured model {ConfiguredModel}",
                skipped,
                repositoryId,
                model,
                configuredModel);
        }

        return written;
    }
}
