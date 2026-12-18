using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Linking;

internal sealed class LinkStore(AppDbContext db) : ILinkStore
{
    private const string ExtractionMethod = "explicit-link/v1";
    private const string LinkerVersion = "linker/1";

    public async Task<IReadOnlySet<string>> GetKnownProjectKeysAsync(WorkspaceId workspace, CancellationToken ct)
    {
        var fromIssues = await db.Issues.AsNoTracking()
            .Where(i => i.WorkspaceId == workspace)
            .Select(i => i.ProjectKey)
            .Distinct()
            .ToListAsync(ct);
        var fromCheckpoints = await db.JiraSyncCheckpoints.AsNoTracking()
            .Where(c => c.WorkspaceId == workspace)
            .Select(c => c.ProjectKey)
            .ToListAsync(ct);

        return fromIssues.Concat(fromCheckpoints).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlySet<string>> GetExistingIssueKeysAsync(
        WorkspaceId workspace,
        IReadOnlyCollection<string> keys,
        CancellationToken ct)
    {
        var wanted = keys.ToArray();
        var found = await db.Issues.AsNoTracking()
            .Where(i => i.WorkspaceId == workspace && wanted.Contains(i.Key))
            .Select(i => i.Key)
            .ToListAsync(ct);

        return found.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> GetIndexedFilesAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyCollection<string> paths,
        CancellationToken ct)
    {
        var wanted = paths.ToArray();
        var rows = await db.Files.AsNoTracking()
            .Where(f => f.WorkspaceId == workspace
                        && f.RepositoryId == repository
                        && f.ValidToVersion == null
                        && wanted.Contains(f.Path))
            .Select(f => new { f.Path, f.Id })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.Path, r => r.Id.Value, StringComparer.Ordinal);
    }

    public async Task<LinkDocumentInfo?> GetDocumentAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string sourcePath,
        CancellationToken ct)
    {
        var path = DeterministicId.NormalizePath(sourcePath);
        var document = await db.Documents.AsNoTracking()
            .SingleOrDefaultAsync(
                d => d.WorkspaceId == workspace && d.RepositoryId == repository && d.SourcePath == path && d.IsActive,
                ct);
        if (document is null)
        {
            return null;
        }

        var documentId = document.Id;
        var sections = await db.Sections.AsNoTracking()
            .Where(s => s.WorkspaceId == workspace && s.DocumentId == documentId && s.Version == document.Version)
            .OrderBy(s => s.Ordinal)
            .Select(s => new LinkSectionInfo(s.Id, s.Level, s.StartLine, s.EndLine))
            .ToListAsync(ct);

        return new LinkDocumentInfo(document.Id, document.Version, document.ContentHash, sections);
    }

    public async Task<int> SaveLinksAsync(WorkspaceId workspace, IReadOnlyList<LinkRecord> links, CancellationToken ct)
    {
        // Everything is checked before the first write, so one bad record stores nothing.
        foreach (var link in links)
        {
            link.Evidence.Validate();
            if (string.IsNullOrWhiteSpace(link.TargetKey))
            {
                throw new ArgumentException("A link requires a target key.", nameof(links));
            }
        }

        var byId = new Dictionary<RelationshipId, LinkRecord>();
        foreach (var link in links)
        {
            byId.TryAdd(
                RelationshipId.ForLink(workspace, link.SourceKind, link.SourceId, link.SourceVersion, link.Type, link.TargetKey),
                link);
        }

        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // The FK alone would accept another workspace's repository, so check ownership explicitly.
        var repositories = byId.Values.Select(l => l.Repository).Distinct().ToList();
        var owned = await db.Repositories.CountAsync(r => r.WorkspaceId == workspace && repositories.Contains(r.Id), ct);
        if (owned != repositories.Count)
        {
            throw new InvalidOperationException("A repository does not belong to the workspace.");
        }

        var ids = byId.Keys.ToList();
        var existing = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace && ids.Contains(r.Id))
            .Select(r => new { r.Id, r.TargetKind, r.TargetId, r.TargetExternalKey })
            .ToDictionaryAsync(r => r.Id, ct);

        var changed = 0;
        var refreshes = new Dictionary<(EntityKind? Kind, Guid? Id, string? External), List<RelationshipId>>();
        foreach (var (id, link) in byId)
        {
            var (kind, targetId, external) = TargetOf(link);
            if (!existing.TryGetValue(id, out var row))
            {
                db.Relationships.Add(new Relationship
                {
                    Id = id,
                    WorkspaceId = workspace,
                    RepositoryId = link.Repository,
                    SourceKind = link.SourceKind,
                    SourceId = link.SourceId,
                    Type = link.Type,
                    TargetKind = kind,
                    TargetId = targetId,
                    TargetExternalKey = external,
                    Origin = Origin.SourceLink,
                    Confidence = Confidence.High,
                    Evidence = new SourceEvidence(null, link.Evidence.ToMarker(), link.Evidence.StartLine, link.Evidence.EndLine),
                    LinkEvidence = link.Evidence,
                    ExtractionMethod = ExtractionMethod,
                    AnalyzerVersion = LinkerVersion,
                    ValidFromVersion = 0,
                });
                changed++;
            }
            else if (row.TargetKind != kind || row.TargetId != targetId || row.TargetExternalKey != external)
            {
                if (!refreshes.TryGetValue((kind, targetId, external), out var group))
                {
                    refreshes[(kind, targetId, external)] = group = [];
                }

                group.Add(id);
            }
        }

        await db.SaveChangesAsync(ct);

        // Only the target moves; the id, evidence and every other column of an existing row stay as they were.
        foreach (var ((kind, targetId, external), group) in refreshes)
        {
            changed += await db.Relationships
                .Where(r => r.WorkspaceId == workspace && group.Contains(r.Id))
                .ExecuteUpdateAsync(
                    r => r
                        .SetProperty(x => x.TargetKind, kind)
                        .SetProperty(x => x.TargetId, targetId)
                        .SetProperty(x => x.TargetExternalKey, external),
                    ct);
        }

        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return changed;
    }

    // ck_relationships_target allows either a resolved target or an external key, never both.
    private static (EntityKind? Kind, Guid? Id, string? External) TargetOf(LinkRecord link) =>
        link.TargetId is { } id && link.TargetKind is { } kind
            ? (kind, id, null)
            : (null, null, link.TargetKey);
}
