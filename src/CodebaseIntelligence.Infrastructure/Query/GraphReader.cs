using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static CodebaseIntelligence.Application.Abstractions.Retrieval.RetrievalLimits;

namespace CodebaseIntelligence.Infrastructure.Query;

internal sealed class GraphReader(AppDbContext db) : IGraphReader
{
    public async Task<IReadOnlyList<GraphNeighbour>> NeighboursAsync(
        WorkspaceId ws,
        IReadOnlyList<SymbolId> seeds,
        int depth,
        int maxItems,
        CancellationToken ct)
    {
        if (seeds.Count == 0 || depth <= 0)
        {
            return [];
        }

        depth = Math.Min(depth, MaxGraphDepth);
        var seedGuids = seeds.Select(s => s.Value).ToArray();
        var published = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(kv => kv.WorkspaceId == ws && kv.Status == KnowledgeVersionStatus.Published)
            .ToDictionaryAsync(kv => kv.RepositoryId, kv => (long)kv.Number, ct);

        var results = new List<GraphNeighbour>();
        var frontier = seeds.ToHashSet();
        var visited = seeds.ToHashSet();
        for (var d = 1; d <= depth && results.Count < maxItems; d++)
        {
            var nextFrontier = new HashSet<SymbolId>();
            var edgeRows = await db.Relationships.IgnoreQueryFilters()
                .Where(r => r.WorkspaceId == ws
                            && r.SourceKind == EntityKind.Symbol
                            && r.TargetKind == EntityKind.Symbol
                            && r.TargetId != null)
                .Where(r =>
                    seedGuids.Contains(r.SourceId)
                    || (r.TargetId != null && seedGuids.Contains(r.TargetId.Value)))
                .Take(maxItems * 4)
                .ToListAsync(ct);

            var symbols = await db.Symbols.IgnoreQueryFilters()
                .Where(s => s.WorkspaceId == ws)
                .ToListAsync(ct);
            var byId = symbols.ToDictionary(s => s.Id);
            var paths = await db.Files.IgnoreQueryFilters()
                .Where(f => f.WorkspaceId == ws)
                .ToDictionaryAsync(f => f.Id, f => f.Path, ct);

            foreach (var edge in edgeRows)
            {
                if (results.Count >= maxItems)
                {
                    break;
                }

                var outgoing = seedGuids.Contains(edge.SourceId);
                var sourceId = new SymbolId(edge.SourceId);
                if (edge.TargetId is not { } tid)
                {
                    continue;
                }

                var targetId = new SymbolId(tid);
                SymbolId neighbourId = outgoing ? targetId : sourceId;
                if (!visited.Add(neighbourId))
                {
                    continue;
                }

                if (!byId.TryGetValue(neighbourId, out var sym) || !IsVisible(sym, published))
                {
                    continue;
                }

                paths.TryGetValue(sym.FileId, out var path);
                var version = published.TryGetValue(sym.RepositoryId, out var v) ? v : 0;
                results.Add(new GraphNeighbour(
                    sym.Id,
                    sym.RepositoryId,
                    sym.Name,
                    sym.QualifiedName,
                    sym.Kind,
                    path ?? string.Empty,
                    sym.Evidence.CommitSha,
                    sym.Evidence.StartLine,
                    sym.Evidence.EndLine,
                    version,
                    edge.Type,
                    outgoing ? "outgoing" : "incoming",
                    d));
                nextFrontier.Add(neighbourId);
            }

            frontier = nextFrontier;
            seedGuids = frontier.Select(s => s.Value).ToArray();
        }

        return results;
    }

    private static bool IsVisible(Symbol sym, IReadOnlyDictionary<RepositoryId, long> published)
    {
        return IsVisibleVersion(sym, published);
    }

    private static bool IsVisibleVersion(Symbol sym, IReadOnlyDictionary<RepositoryId, long> published) =>
        published.TryGetValue(sym.RepositoryId, out var p)
        && sym.ValidFromVersion <= p
        && (sym.ValidToVersion is null || sym.ValidToVersion > p);
}
