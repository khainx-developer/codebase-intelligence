using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Query;

public sealed class PagingTests
{
    [Fact]
    public async Task Pages_120_items_by_50()
    {
        var rows = Enumerable.Range(0, 120)
            .Select(i => new SymbolRow(
                SymbolId.For(RepositoryId.New(), $"s{i}"),
                $"N{i}",
                $"Q{i}",
                SymbolKind.Class,
                SourceLanguage.CSharp,
                RepositoryId.New(),
                FileId.For(RepositoryId.New(), $"f{i}.cs", 1),
                $"f{i}.cs",
                new string('a', 40),
                1,
                2))
            .OrderBy(r => r.Id.Value)
            .ToList();

        var reader = new ListReader(rows);
        var svc = new KnowledgeQueryService(reader, new NoRelationships());
        var all = new List<SymbolDto>();
        string? cursor = null;
        for (var pageNum = 0; pageNum < 3; pageNum++)
        {
            var page = await svc.FindSymbolsAsync(WorkspaceId.New(), null, null, new SymbolFilter(null, null, null), new PageRequest(50, cursor), CancellationToken.None);
            Assert.Equal(ServiceOutcome.Ok, page.Outcome);
            all.AddRange(page.Value!.Items);
            if (pageNum < 2)
            {
                Assert.NotNull(page.Value.NextCursor);
                Assert.Equal(50, page.Value.Items.Count);
            }
            else
            {
                Assert.Null(page.Value.NextCursor);
                Assert.Equal(20, page.Value.Items.Count);
            }

            cursor = page.Value.NextCursor;
        }

        Assert.Equal(120, all.Count);
        Assert.Equal(all.Count, all.DistinctBy(x => x.Id).Count());
    }

    private sealed class ListReader(IReadOnlyList<SymbolRow> rows) : IKnowledgeReader
    {
        public Task<IReadOnlyList<SymbolRow>> FindByNameAsync(WorkspaceId ws, string? name, string? qualifiedName, SymbolFilter filter, SymbolSortKey? after, int take, CancellationToken ct)
        {
            var q = rows.AsEnumerable();
            if (after is not null)
            {
                q = q.Where(r => r.Id.Value.CompareTo(after.Id.Value) > 0);
            }

            return Task.FromResult<IReadOnlyList<SymbolRow>>(q.OrderBy(r => r.Id.Value).Take(take).ToList());
        }

        public Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(WorkspaceId ws, string tsQuery, SymbolFilter filter, RankKey? after, int take, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<FileRow>> FindFilesAsync(WorkspaceId ws, string? tsQuery, FileFilter filter, FileSortKey? after, int take, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<SymbolHit>> FindExactAsync(WorkspaceId ws, ChunkScope scope, string identifier, int limit, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(WorkspaceId ws, ChunkScope scope, string orQuery, int limit, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class NoRelationships : IRelationshipReader
    {
        public Task<IReadOnlyList<EdgeRow>> OutgoingAsync(WorkspaceId ws, IReadOnlyCollection<SymbolId> sources, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<EdgeRow>>([]);
    }
}
