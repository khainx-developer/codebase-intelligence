using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class ChunkEmbeddingServiceTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    private static ChunkEmbeddingService Create(
        MemoryStore store,
        IEmbeddingProvider provider,
        int batchSize = 64,
        string configuredModel = "current",
        ILogger<ChunkEmbeddingService>? logger = null) =>
        new(
            store,
            provider,
            Options.Create(new EmbeddingOptions { Tei = new TeiEmbeddingOptions { BatchSize = batchSize, Model = configuredModel } }),
            logger ?? NullLogger<ChunkEmbeddingService>.Instance);

    [Fact]
    public async Task One_thousand_chunks_in_batches_of_64_make_16_provider_calls()
    {
        var store = new MemoryStore(1000);
        var provider = new CountingProvider();

        var written = await Create(store, provider).EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(16, provider.Calls);
        Assert.Equal(1000, written);
        Assert.Equal(1000, store.UpsertedRows);
        Assert.Equal(1000, store.Embeddings.Count);
    }

    [Fact]
    public async Task A_writer_that_is_not_the_configured_model_writes_nothing_and_the_skips_are_logged()
    {
        var store = new MemoryStore(10);
        foreach (var id in store.ChunkIds.Take(4))
        {
            store.Embeddings[id] = ("configured-model", store.Hashes[id]);
        }

        var logger = new CapturingLogger();

        var written = await Create(store, new CountingProvider(), configuredModel: "configured-model", logger: logger)
            .EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(0, written);
        Assert.Equal(0, store.UpsertedRows);
        Assert.Equal(4, store.Embeddings.Values.Count(e => e.Model == "configured-model"));
        Assert.Equal(4, store.Embeddings.Count);
        var skip = Assert.Single(logger.Entries, e => e.Level == LogLevel.Information && e.Fields.ContainsKey("SkippedCount"));
        Assert.Equal(10, skip.Fields["SkippedCount"]);
        Assert.Equal("current", skip.Fields["WriterModel"]);
        Assert.Equal("configured-model", skip.Fields["ConfiguredModel"]);
    }

    [Fact]
    public async Task Rerun_after_a_failure_embeds_only_chunks_without_a_vector()
    {
        var store = new MemoryStore(200);
        var failing = new CountingProvider { FailOnCall = 3 };

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(store, failing, batchSize: 50).EmbedMissingAsync(Repository, CancellationToken.None));
        Assert.Equal(100, store.Embeddings.Count);

        var healthy = new CountingProvider();
        var written = await Create(store, healthy, batchSize: 50).EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(100, written);
        Assert.Equal(2, healthy.Calls);
        Assert.Equal(200, store.Embeddings.Count);
        Assert.Equal(200, store.UpsertedRows);
    }

    [Fact]
    public async Task Cancellation_keeps_finished_batches_and_a_rerun_completes()
    {
        var store = new MemoryStore(120);
        using var cts = new CancellationTokenSource();
        var provider = new CountingProvider { OnCall = n => { if (n == 2) { cts.Cancel(); } } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create(store, provider, batchSize: 40).EmbedMissingAsync(Repository, cts.Token));
        Assert.Equal(40, store.Embeddings.Count);

        await Create(store, new CountingProvider(), batchSize: 40).EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(120, store.Embeddings.Count);
    }

    [Fact]
    public async Task Vectors_under_another_model_are_replaced_and_a_second_run_writes_nothing()
    {
        var store = new MemoryStore(10);
        foreach (var id in store.ChunkIds.Take(4))
        {
            store.Embeddings[id] = ("old", store.Hashes[id]);
        }

        var service = Create(store, new CountingProvider());
        var first = await service.EmbedMissingAsync(Repository, CancellationToken.None);
        var second = await service.EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(10, first);
        Assert.Equal(0, second);
        Assert.All(store.Embeddings.Values, e => Assert.Equal("current", e.Model));
    }

    [Fact]
    public async Task Empty_and_whitespace_texts_are_never_sent_to_the_provider()
    {
        var store = new MemoryStore(3);
        store.SetText(store.ChunkIds[0], "");
        store.SetText(store.ChunkIds[1], "   \n\t");
        var provider = new CountingProvider();

        var written = await Create(store, provider).EmbedMissingAsync(Repository, CancellationToken.None);

        Assert.Equal(1, written);
        Assert.DoesNotContain(provider.Texts, t => string.IsNullOrWhiteSpace(t));
        Assert.Equal([store.ChunkIds[2]], store.Embeddings.Keys.ToList());
    }

    private sealed class CapturingLogger : ILogger<ChunkEmbeddingService>
    {
        public List<(LogLevel Level, Dictionary<string, object?> Fields)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var fields = (state as IEnumerable<KeyValuePair<string, object?>>)?.ToDictionary(kv => kv.Key, kv => kv.Value) ?? [];
            Entries.Add((logLevel, fields));
        }
    }

    private sealed class CountingProvider : IEmbeddingProvider
    {
        public int Calls { get; private set; }
        public List<string> Texts { get; } = [];
        public int? FailOnCall { get; init; }
        public Action<int>? OnCall { get; init; }
        public string Model => "current";
        public int Dimension => EmbeddingOptions.RequiredDimension;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
        {
            Calls++;
            Texts.AddRange(texts);
            OnCall?.Invoke(Calls);
            ct.ThrowIfCancellationRequested();
            if (Calls == FailOnCall)
            {
                throw new EmbeddingUnavailableException("down");
            }

            return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => new float[Dimension]).ToList());
        }
    }

    private sealed class MemoryStore : IKnowledgeIndexStore
    {
        private readonly Dictionary<ChunkId, string> _texts = [];

        public MemoryStore(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var id = new ChunkId(Guid.NewGuid());
                ChunkIds.Add(id);
                _texts[id] = "text " + i;
                Hashes[id] = "hash" + i;
            }
        }

        public void SetText(ChunkId id, string text) => _texts[id] = text;

        public List<ChunkId> ChunkIds { get; } = [];
        public Dictionary<ChunkId, string> Hashes { get; } = [];
        public Dictionary<ChunkId, (string Model, string Hash)> Embeddings { get; } = [];
        public int UpsertedRows { get; private set; }

        public Task<IReadOnlyList<ChunkId>> FindChunksNeedingEmbeddingAsync(RepositoryId repo, string model, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkId>>(ChunkIds
                .Where(id => !Embeddings.TryGetValue(id, out var e) || e.Model != model || e.Hash != Hashes[id])
                .ToList());

        public Task<IReadOnlyList<ChunkForEmbedding>> GetChunksForEmbeddingAsync(RepositoryId repo, IReadOnlyList<ChunkId> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkForEmbedding>>(ids
                .Select(id => new ChunkForEmbedding(id, Workspace, repo, _texts[id], Hashes[id]))
                .ToList());

        public Task<int> UpsertEmbeddingsAsync(IReadOnlyList<ChunkEmbeddingWrite> rows, int dimension, string configuredModel, CancellationToken ct)
        {
            var skipped = 0;
            foreach (var row in rows)
            {
                if (row.Model != configuredModel)
                {
                    skipped++;
                    continue;
                }

                Embeddings[row.ChunkId] = (row.Model, row.ContentHash);
                UpsertedRows++;
            }

            return Task.FromResult(skipped);
        }

        public Task<IReadOnlyList<RepositoryToIndex>> FindRepositoriesNeedingIndexAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<ChunkableSymbol>> GetChunkableSymbolsAsync(RepositoryId repo, long publishedVersion, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<ChunkableFile>> GetMarkdownFilesAsync(RepositoryId repo, long publishedVersion, CancellationToken ct) => throw new NotSupportedException();

        public Task UpsertChunksAsync(RepositoryId repo, long version, IReadOnlyList<SourceChunk> chunks, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<RepositoryId>> FindRepositoriesNeedingEmbeddingAsync(string model, CancellationToken ct) => throw new NotSupportedException();
    }
}
