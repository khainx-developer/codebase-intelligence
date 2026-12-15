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
        public Task<IReadOnlyList<ChunkHit>> SearchFtsAsync(WorkspaceId ws, ChunkScope scope, string tsQuery, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkHit>>([]);

        public Task<IReadOnlyList<ChunkHit>> SearchVectorAsync(
            WorkspaceId ws,
            ChunkScope scope,
            float[] vector,
            string model,
            double minSimilarity,
            int limit,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkHit>>([]);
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
}
