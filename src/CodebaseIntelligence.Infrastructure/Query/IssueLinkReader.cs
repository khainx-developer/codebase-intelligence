using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Query;

internal sealed class IssueLinkReader(AppDbContext db) : IIssueLinkReader
{
    public async Task<IReadOnlyList<LinkEdgeRow>> GetIssueEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<IssueId> issues,
        IReadOnlyCollection<string> keys,
        int take,
        CancellationToken ct)
    {
        if (issues.Count == 0)
        {
            return [];
        }

        var ids = issues.Select(i => i.Value).ToArray();
        var keyList = keys.ToArray();

        // Matches the (WorkspaceId, SourceId, Type), (WorkspaceId, TargetId, Type) and (WorkspaceId, TargetExternalKey) indexes.
        var edges = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == ws
                        && r.ValidToVersion == null
                        && ((r.SourceKind == EntityKind.Issue && ids.Contains(r.SourceId))
                            || (r.TargetKind == EntityKind.Issue && r.TargetId != null && ids.Contains(r.TargetId.Value))
                            || (r.TargetExternalKey != null && keyList.Contains(r.TargetExternalKey))))
            .OrderBy(r => r.Id)
            .Take(take)
            .ToListAsync(ct);
        return await ToRowsAsync(ws, edges, ct);
    }

    public async Task<IReadOnlyList<LinkEdgeRow>> GetOutgoingEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<Guid> sourceIds,
        IReadOnlyCollection<RelationshipType> types,
        int take,
        CancellationToken ct)
    {
        if (sourceIds.Count == 0 || types.Count == 0)
        {
            return [];
        }

        var ids = sourceIds.ToArray();
        var typeList = types.ToArray();
        var edges = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == ws
                        && r.ValidToVersion == null
                        && ids.Contains(r.SourceId)
                        && typeList.Contains(r.Type))
            .OrderBy(r => r.Id)
            .Take(take)
            .ToListAsync(ct);
        return await ToRowsAsync(ws, edges, ct);
    }

    private async Task<IReadOnlyList<LinkEdgeRow>> ToRowsAsync(WorkspaceId ws, List<Relationship> edges, CancellationToken ct)
    {
        var fileIds = edges
            .Where(e => e.TargetKind == EntityKind.File && e.TargetId is not null)
            .Select(e => new FileId(e.TargetId!.Value))
            .Distinct()
            .ToArray();
        var files = fileIds.Length == 0
            ? []
            : await db.Files.AsNoTracking()
                .Where(f => f.WorkspaceId == ws && fileIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id.Value, f => (f.Path, f.CommitSha), ct);

        return edges.Select(e =>
        {
            string? path = null;
            string? sha = null;
            if (e.TargetKind == EntityKind.File && e.TargetId is { } target && files.TryGetValue(target, out var file))
            {
                (path, sha) = file;
            }

            return new LinkEdgeRow(
                e.Id,
                e.SourceKind,
                e.SourceId,
                e.Type,
                e.TargetKind,
                e.TargetId,
                e.TargetExternalKey,
                e.Origin,
                e.RepositoryId,
                e.Evidence,
                e.LinkEvidence,
                path,
                sha);
        }).ToList();
    }
}
