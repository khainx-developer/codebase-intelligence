using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Query;

public sealed class DependencyTraversalTests
{
    private static readonly WorkspaceId Ws = WorkspaceId.New();
    private static readonly SymbolId A = SymbolId.For(RepositoryId.New(), "a");
    private static readonly SymbolId B = SymbolId.For(RepositoryId.New(), "b");
    private static readonly SymbolId C = SymbolId.For(RepositoryId.New(), "c");
    private static readonly SymbolId D = SymbolId.For(RepositoryId.New(), "d");
    private static readonly RepositoryId Repo = RepositoryId.New();

    [Fact]
    public async Task Depth_1_2_3_edge_counts()
    {
        var graph = new Dictionary<SymbolId, IReadOnlyList<EdgeRow>>
        {
            [A] = [Edge(A, B, 1)],
            [B] = [Edge(B, C, 2)],
            [C] = [Edge(C, D, 3)],
        };
        var svc = new KnowledgeQueryService(new FakeReader { Symbol = Detail(A) }, new FakeRelationships(graph));
        for (var depth = 1; depth <= 3; depth++)
        {
            var page = await svc.GetDependenciesAsync(Ws, A, depth, new PageRequest(500, null), CancellationToken.None);
            Assert.Equal(ServiceOutcome.Ok, page.Outcome);
            Assert.Equal(depth, page.Value!.Items.Count);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task Invalid_depth_returns_invalid(int depth)
    {
        var svc = new KnowledgeQueryService(new FakeReader { Symbol = Detail(A) }, new FakeRelationships([]));
        var page = await svc.GetDependenciesAsync(Ws, A, depth, new PageRequest(50, null), CancellationToken.None);
        Assert.Equal(ServiceOutcome.Invalid, page.Outcome);
    }

    [Fact]
    public async Task Cycle_terminates_without_duplicate_edges()
    {
        var graph = new Dictionary<SymbolId, IReadOnlyList<EdgeRow>>
        {
            [A] = [Edge(A, B, 1)],
            [B] = [Edge(B, A, 2)],
        };
        var svc = new KnowledgeQueryService(new FakeReader { Symbol = Detail(A) }, new FakeRelationships(graph));
        var page = await svc.GetDependenciesAsync(Ws, A, 3, new PageRequest(50, null), CancellationToken.None);
        Assert.Equal(2, page.Value!.Items.Count);
        Assert.False(page.Value.Truncated);
        Assert.Empty(page.Value.Warnings);
    }

    [Fact]
    public async Task External_target_preserved()
    {
        var graph = new Dictionary<SymbolId, IReadOnlyList<EdgeRow>>
        {
            [A] = [new EdgeRow(RelationshipId.For(EntityKind.Symbol, A.Value, RelationshipType.Calls, null, null, "ext"), A, Repo, RelationshipType.Calls, null, "ext", Origin.Deterministic, Confidence.High, null, "p", "sha", 1, 1, "m", "v")],
        };
        var svc = new KnowledgeQueryService(new FakeReader { Symbol = Detail(A) }, new FakeRelationships(graph));
        var page = await svc.GetDependenciesAsync(Ws, A, 1, new PageRequest(50, null), CancellationToken.None);
        Assert.Equal("ext", page.Value!.Items[0].TargetExternalKey);
        Assert.Null(page.Value.Items[0].TargetSymbolId);
    }

    private static EdgeRow Edge(SymbolId from, SymbolId to, int line) =>
        new(RelationshipId.For(EntityKind.Symbol, from.Value, RelationshipType.Calls, EntityKind.Symbol, to.Value, null), from, Repo, RelationshipType.Calls, to, null, Origin.Deterministic, Confidence.High, null, "f.cs", "sha", line, line, "m", "v");

    private sealed class FakeReader : IKnowledgeReader
    {
        public SymbolDetailRow? Symbol { get; init; }

        public Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct) =>
            Task.FromResult(Symbol);

        public Task<IReadOnlyList<SymbolRow>> FindByNameAsync(WorkspaceId ws, string? name, string? qualifiedName, SymbolFilter filter, SymbolSortKey? after, int take, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(WorkspaceId ws, string tsQuery, SymbolFilter filter, RankKey? after, int take, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<FileRow>> FindFilesAsync(WorkspaceId ws, string? tsQuery, FileFilter filter, FileSortKey? after, int take, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<SymbolHit>> FindExactAsync(WorkspaceId ws, ChunkScope scope, string identifier, int limit, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(WorkspaceId ws, ChunkScope scope, string orQuery, int limit, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FakeRelationships(Dictionary<SymbolId, IReadOnlyList<EdgeRow>> graph) : IRelationshipReader
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<EdgeRow>> OutgoingAsync(WorkspaceId ws, IReadOnlyCollection<SymbolId> sources, int take, CancellationToken ct)
        {
            Calls++;
            var list = new List<EdgeRow>();
            foreach (var s in sources)
            {
                if (graph.TryGetValue(s, out var edges))
                {
                    list.AddRange(edges);
                }
            }

            return Task.FromResult<IReadOnlyList<EdgeRow>>(list.Take(take).ToList());
        }
    }

    private static SymbolDetailRow Detail(SymbolId id) =>
        new(id, "n", "q", SymbolKind.Class, SourceLanguage.CSharp, Repo, default, "p", "sha", 1, 2, null, null, null, "m", "v");
}
