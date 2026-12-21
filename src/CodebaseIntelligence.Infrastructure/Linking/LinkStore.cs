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
    private const string CandidateExtractionMethod = "candidate-link/v1";
    private static readonly string[] SourceCommentLanguages = ["CSharp", "TypeScript", "JavaScript"];

    // Methods and functions are left out: their names are too common to name a file reliably.
    private static readonly SymbolKind[] TypeKinds = [SymbolKind.Class, SymbolKind.Interface, SymbolKind.Struct, SymbolKind.Enum, SymbolKind.Record];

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

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTypeSymbolFilePathsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyCollection<string> names,
        CancellationToken ct)
    {
        var wanted = names.ToArray();
        var kinds = TypeKinds;
        var rows = await (from s in db.Symbols.AsNoTracking()
                          join f in db.Files.AsNoTracking() on s.FileId equals f.Id
                          where s.WorkspaceId == workspace
                                && s.RepositoryId == repository
                                && s.ValidToVersion == null
                                && kinds.Contains(s.Kind)
                                && wanted.Contains(s.Name)
                          select new { s.Name, f.Path })
            .Distinct()
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(r => r.Path).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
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

    public async Task<int> SaveCandidatesAsync(WorkspaceId workspace, IReadOnlyList<CandidateLinkRecord> candidates, CancellationToken ct)
    {
        // Everything is checked before the first write, so one bad record stores nothing.
        foreach (var candidate in candidates)
        {
            CandidateLinkRules.Validate(candidate.Confidence, LinkReviewStatus.Proposed, candidate.Evidence);
            if (string.IsNullOrWhiteSpace(candidate.IssueKey))
            {
                throw new ArgumentException("A candidate link requires an issue key.", nameof(candidates));
            }
        }

        var byId = new Dictionary<RelationshipId, CandidateLinkRecord>();
        foreach (var candidate in candidates)
        {
            var issueId = IssueId.For(workspace, candidate.IssueKey).Value;
            byId.TryAdd(
                RelationshipId.ForLink(workspace, EntityKind.Issue, issueId, null, RelationshipType.RelatesToFile, DeterministicId.NormalizePath(candidate.Path)),
                candidate);
        }

        if (byId.Count == 0)
        {
            return 0;
        }

        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var repositories = byId.Values.Select(c => c.Repository).Distinct().ToList();
        var owned = await db.Repositories.CountAsync(r => r.WorkspaceId == workspace && repositories.Contains(r.Id), ct);
        if (owned != repositories.Count)
        {
            throw new InvalidOperationException("A repository does not belong to the workspace.");
        }

        // Writers for one repository take the lock in a fixed order. The existence read below is only correct while no
        // other run inserts the same candidates; without the lock a concurrent run fails on the primary key.
        foreach (var repository in repositories.OrderBy(r => r.Value))
        {
            var lockKey = $"candidate-links:{repository.Value}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        }

        var ids = byId.Keys.ToList();
        var existing = (await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace && ids.Contains(r.Id))
            .Select(r => r.Id)
            .ToListAsync(ct))
            .ToHashSet();

        // A candidate is written once. A re-run, or a later document version that names the pair again, keeps the first row.
        var changed = 0;
        foreach (var (id, candidate) in byId)
        {
            if (existing.Contains(id))
            {
                continue;
            }

            var evidence = candidate.Evidence;
            db.Relationships.Add(new Relationship
            {
                Id = id,
                WorkspaceId = workspace,
                RepositoryId = candidate.Repository,
                SourceKind = EntityKind.Issue,
                SourceId = IssueId.For(workspace, candidate.IssueKey).Value,
                Type = RelationshipType.RelatesToFile,
                TargetKind = EntityKind.File,
                TargetId = candidate.FileId,
                Origin = Origin.Candidate,
                Confidence = candidate.Confidence,
                Evidence = new SourceEvidence(null, evidence.ToMarker(), evidence.StartLine, evidence.EndLine),
                LinkEvidence = evidence,
                CandidateConfidence = candidate.Confidence,
                CandidateStatus = LinkReviewStatus.Proposed,
                ExtractionMethod = CandidateExtractionMethod,
                AnalyzerVersion = LinkerVersion,
                ValidFromVersion = 0,
            });
            changed++;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return changed;
    }

    public async Task<IReadOnlyList<SourceChunkText>> GetCurrentSourceChunksAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        CancellationToken ct)
    {
        var languages = SourceCommentLanguages;
        return await db.SourceChunks.AsNoTracking()
            .Where(c => c.WorkspaceId == workspace
                        && c.RepositoryId == repository
                        && c.ValidToVersion == null
                        && c.Language != null
                        && languages.Contains(c.Language))
            .OrderBy(c => c.Path)
            .ThenBy(c => c.StartLine)
            .Select(c => new SourceChunkText(c.Path, c.Language!, c.CommitSha, c.StartLine, c.Text))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CandidateLinkRow>> GetCandidateLinksAsync(WorkspaceId workspace, string issueKey, CancellationToken ct)
    {
        var issueId = IssueId.For(workspace, issueKey).Value;
        var rows = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace
                        && r.Origin == Origin.Candidate
                        && r.SourceKind == EntityKind.Issue
                        && r.SourceId == issueId
                        && r.Type == RelationshipType.RelatesToFile)
            .Select(r => new { FileId = r.TargetId!.Value, r.CandidateConfidence, r.CandidateStatus, r.LinkEvidence })
            .ToListAsync(ct);

        // The path is not on the row (a resolved target holds only its id), so it is read from the file row.
        var fileIds = rows.Select(r => new FileId(r.FileId)).Distinct().ToArray();
        var paths = fileIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Files.AsNoTracking()
                .Where(f => f.WorkspaceId == workspace && fileIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id.Value, f => f.Path, ct);

        return rows
            .Where(r => paths.ContainsKey(r.FileId) && r.CandidateConfidence is not null && r.CandidateStatus is not null && r.LinkEvidence is not null)
            .OrderBy(r => paths[r.FileId], StringComparer.Ordinal)
            .Select(r => new CandidateLinkRow(paths[r.FileId], r.FileId, r.CandidateConfidence!.Value, r.CandidateStatus!.Value, r.LinkEvidence!))
            .ToList();
    }

    // ck_relationships_target allows either a resolved target or an external key, never both.
    private static (EntityKind? Kind, Guid? Id, string? External) TargetOf(LinkRecord link) =>
        link.TargetId is { } id && link.TargetKind is { } kind
            ? (kind, id, null)
            : (null, null, link.TargetKey);
}
