using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Query;

internal sealed class RelationshipReader(AppDbContext db) : IRelationshipReader
{
    public async Task<IReadOnlyList<EdgeRow>> OutgoingAsync(
        WorkspaceId ws,
        IReadOnlyCollection<SymbolId> sources,
        int take,
        CancellationToken ct)
    {
        if (sources.Count == 0)
        {
            return [];
        }

        var sourceGuids = sources.Select(s => s.Value).ToArray();
        var publishedByRepo = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(kv => kv.WorkspaceId == ws && kv.Status == KnowledgeVersionStatus.Published)
            .ToDictionaryAsync(kv => kv.RepositoryId, kv => kv.Number, ct);

        var candidates = await db.Relationships.IgnoreQueryFilters()
            .Where(r => r.WorkspaceId == ws && r.SourceKind == EntityKind.Symbol)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        var edges = candidates
            .Where(r => sourceGuids.Contains(r.SourceId) && IsVisible(r, publishedByRepo))
            .Take(take)
            .ToList();

        var symbols = await db.Symbols.IgnoreQueryFilters()
            .Where(s => s.WorkspaceId == ws)
            .ToListAsync(ct);
        var repoBySource = symbols
            .Where(s => sourceGuids.Contains(s.Id.Value))
            .ToDictionary(s => s.Id.Value, s => s.RepositoryId);

        var fileIds = edges
            .Where(e => e.Evidence.FileId is not null)
            .Select(e => e.Evidence.FileId!.Value)
            .Distinct()
            .ToHashSet();
        var paths = new Dictionary<FileId, string>();
        if (fileIds.Count > 0)
        {
            var pathRows = await db.Files.IgnoreQueryFilters().AsNoTracking()
                .Where(f => f.WorkspaceId == ws)
                .ToListAsync(ct);
            foreach (var file in pathRows.Where(f => fileIds.Contains(f.Id)))
            {
                paths[file.Id] = file.Path;
            }
        }

        return edges.Select(e =>
        {
            repoBySource.TryGetValue(e.SourceId, out var repoId);
            if (e.RepositoryId is not null)
            {
                repoId = e.RepositoryId.Value;
            }

            paths.TryGetValue(e.Evidence.FileId ?? default, out var path);
            return new EdgeRow(
                e.Id,
                new SymbolId(e.SourceId),
                repoId,
                e.Type,
                e.TargetKind == EntityKind.Symbol && e.TargetId is { } tid ? new SymbolId(tid) : null,
                e.TargetExternalKey,
                e.Origin,
                e.Confidence,
                e.Evidence.FileId,
                path ?? string.Empty,
                e.Evidence.CommitSha,
                e.Evidence.StartLine,
                e.Evidence.EndLine,
                e.ExtractionMethod,
                e.AnalyzerVersion);
        }).ToList();
    }

    private static bool IsVisible(Relationship r, Dictionary<RepositoryId, int> publishedByRepo)
    {
        if (r.RepositoryId is not { } repo || !publishedByRepo.TryGetValue(repo, out var p))
        {
            return false;
        }

        return r.ValidFromVersion <= p && (r.ValidToVersion is null || r.ValidToVersion > p);
    }
}
