using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using CodebaseIntelligence.Retrieval;

namespace CodebaseIntelligence.UnitTests.Retrieval;

public sealed class HybridRetrieverTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly SymbolId Symbol = new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));

    [Fact]
    public async Task RetrieveAsync_uses_exact_match_for_qualified_identifier()
    {
        var reader = new FakeReader();
        reader.ExactHit = SymbolHit(Symbol, "App.CustomerService");
        var retriever = new HybridRetriever(reader, new FakeChunkSearch(), new FakeGraph(), new HashingEmbeddingProvider());

        var (hits, warnings) = await retriever.RetrieveAsync(
            Workspace,
            "App.CustomerService",
            new ChunkScope(null, null, null),
            maxResults: 5,
            graphDepth: 0,
            CancellationToken.None);

        Assert.Empty(warnings);
        Assert.Contains(hits, h => h.SymbolId == Symbol);
        Assert.Contains(hits, h => h.Strategies.Contains("exact"));
    }

    [Fact]
    public async Task RetrieveAsync_returns_warning_when_embedding_unavailable()
    {
        var reader = new FakeReader();
        var retriever = new HybridRetriever(reader, new FakeChunkSearch(), new FakeGraph(), new ThrowingEmbedding());

        var (_, warnings) = await retriever.RetrieveAsync(
            Workspace,
            "how does billing work",
            new ChunkScope(null, null, null),
            maxResults: 5,
            graphDepth: 0,
            CancellationToken.None);

        Assert.Contains(warnings, w => w.Contains("vector search unavailable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RetrieveAsync_embeds_the_question_through_the_query_path_only()
    {
        var provider = new RecordingEmbedding();
        var retriever = new HybridRetriever(new FakeReader(), new FakeChunkSearch(), new FakeGraph(), provider);

        await retriever.RetrieveAsync(Workspace, "how does billing work", new ChunkScope(null, null, null), 5, 0, CancellationToken.None);

        Assert.Equal(["how does billing work"], provider.QueryCalls);
        Assert.Equal(0, provider.EmbedCalls);
    }

    [Fact]
    public async Task RetrieveAsync_passes_the_provider_similarity_floor_to_vector_search()
    {
        var provider = new RecordingEmbedding();
        var search = new FakeChunkSearch();
        var retriever = new HybridRetriever(new FakeReader(), search, new FakeGraph(), provider);

        await retriever.RetrieveAsync(Workspace, "how does billing work", new ChunkScope(null, null, null), 5, 0, CancellationToken.None);

        Assert.Equal(0.62, search.MinSimilarity);
        Assert.Equal("recording", search.Model);
    }

    [Fact]
    public async Task RetrieveAsync_keeps_hits_returned_by_the_vector_store()
    {
        var chunkId = new ChunkId(Guid.NewGuid());
        var search = new FakeChunkSearch
        {
            VectorHits = [new ChunkHit(chunkId, null, Repository, "App.cs", "sha", 1, 5, "snippet", 1, 0.9f)],
        };
        var retriever = new HybridRetriever(new FakeReader(), search, new FakeGraph(), new RecordingEmbedding());

        var (hits, warnings) = await retriever.RetrieveAsync(Workspace, "how does billing work", new ChunkScope(null, null, null), 5, 0, CancellationToken.None);

        Assert.Empty(warnings);
        Assert.Contains(hits, h => h.ChunkId == chunkId && h.Strategies.Contains("vector"));
    }

    private static SymbolHit SymbolHit(SymbolId id, string qualified) =>
        new(id, Repository, "CustomerService", qualified, SymbolKind.Class, "App.cs", "sha", 1, 20, 1, 0.9f);

    private sealed class FakeReader : IKnowledgeReader
    {
        public SymbolHit? ExactHit { get; set; }

        public Task<IReadOnlyList<SymbolHit>> FindExactAsync(WorkspaceId ws, ChunkScope scope, string identifier, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SymbolHit>>(ExactHit is null ? [] : [ExactHit]);

        public Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(WorkspaceId ws, ChunkScope scope, string tsQuery, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SymbolHit>>([]);

        public Task<IReadOnlyList<SymbolRow>> FindByNameAsync(WorkspaceId ws, string? name, string? qualifiedName, SymbolFilter filter, SymbolSortKey? after, int take, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(WorkspaceId ws, string tsQuery, SymbolFilter filter, RankKey? after, int take, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FileRow>> FindFilesAsync(WorkspaceId ws, string? tsQuery, FileFilter filter, FileSortKey? after, int take, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeChunkSearch : IChunkSearchStore
    {
        public IReadOnlyList<ChunkHit> VectorHits { get; init; } = [];
        public double? MinSimilarity { get; private set; }
        public string? Model { get; private set; }

        public Task<IReadOnlyList<ChunkHit>> SearchFtsAsync(WorkspaceId ws, ChunkScope scope, string tsQuery, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkHit>>([]);

        public Task<IReadOnlyList<ChunkHit>> SearchVectorAsync(
            WorkspaceId ws,
            ChunkScope scope,
            float[] vector,
            string model,
            double minSimilarity,
            int limit,
            CancellationToken ct)
        {
            MinSimilarity = minSimilarity;
            Model = model;
            return Task.FromResult(VectorHits);
        }
    }

    private sealed class FakeGraph : IGraphReader
    {
        public Task<IReadOnlyList<GraphNeighbour>> NeighboursAsync(WorkspaceId ws, IReadOnlyList<SymbolId> seeds, int depth, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GraphNeighbour>>([]);
    }

    private sealed class ThrowingEmbedding : IEmbeddingProvider
    {
        public string Model => "x";
        public int Dimension => EmbeddingOptions.RequiredDimension;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) =>
            throw new EmbeddingUnavailableException("down");
    }

    private sealed class RecordingEmbedding : IEmbeddingProvider
    {
        public List<string> QueryCalls { get; } = [];
        public int EmbedCalls { get; private set; }
        public string Model => "recording";
        public int Dimension => EmbeddingOptions.RequiredDimension;
        public double MinSimilarity => 0.62;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
        {
            EmbedCalls++;
            return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => new float[Dimension]).ToList());
        }

        public Task<float[]> EmbedQueryAsync(string question, CancellationToken ct)
        {
            QueryCalls.Add(question);
            return Task.FromResult(new float[Dimension]);
        }
    }
}
