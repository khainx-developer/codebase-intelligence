using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Documents;

internal sealed class DocumentReader(AppDbContext db) : IDocumentReader
{
    public async Task<DocumentRow?> GetDocumentAsync(WorkspaceId ws, DocumentId id, CancellationToken ct)
    {
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.WorkspaceId == ws && d.Id == id && d.IsActive)
            .SingleOrDefaultAsync(ct);
        return document is null ? null : ToRow(document);
    }

    public async Task<IReadOnlyList<DocumentRow>> GetDocumentsAsync(
        WorkspaceId ws,
        IReadOnlyCollection<DocumentId> ids,
        CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var list = ids.ToArray();
        var rows = await db.Documents.AsNoTracking()
            .Where(d => d.WorkspaceId == ws && d.IsActive && list.Contains(d.Id))
            .OrderBy(d => d.SourcePath)
            .ToListAsync(ct);
        return rows.Select(ToRow).ToList();
    }

    public async Task<SectionRow?> GetSectionAsync(WorkspaceId ws, DocumentId document, SectionId section, CancellationToken ct)
    {
        var row = await ActiveSections(ws)
            .Where(s => s.DocumentId == document && s.Id == section)
            .SingleOrDefaultAsync(ct);
        return row is null ? null : ToRow(row);
    }

    public async Task<SectionRow?> GetSectionByHeadingPathAsync(
        WorkspaceId ws,
        DocumentId document,
        string headingPath,
        CancellationToken ct)
    {
        // A document has a bounded number of sections; the path is resolved in memory from titles and parents only.
        var outline = await ActiveSections(ws)
            .Where(s => s.DocumentId == document)
            .OrderBy(s => s.Ordinal)
            .Select(s => new { s.Id, s.Ordinal, s.ParentOrdinal, s.Level, s.Title })
            .ToListAsync(ct);
        var byOrdinal = outline.ToDictionary(s => s.Ordinal);

        foreach (var candidate in outline.Where(s => s.Level > 0))
        {
            var titles = new List<string>();
            var cursor = candidate;
            while (cursor is not null)
            {
                if (cursor.Level > 0)
                {
                    titles.Add(cursor.Title);
                }

                cursor = cursor.ParentOrdinal is { } parent && byOrdinal.TryGetValue(parent, out var up) ? up : null;
            }

            titles.Reverse();
            if (string.Equals(string.Join(HeadingPaths.Separator, titles), headingPath, StringComparison.Ordinal))
            {
                return await GetSectionAsync(ws, document, candidate.Id, ct);
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<DocumentHitRow>> SearchAsync(
        WorkspaceId ws,
        RepositoryId? repository,
        string tsQuery,
        DocumentCursor? after,
        int take,
        CancellationToken ct)
    {
        var hasRepo = repository is not null;
        var repoId = repository?.Value ?? Guid.Empty;
        var hasAfter = after is not null;
        var afterScore = after?.Score ?? 0f;
        var afterOrdinal = after?.SourceOrdinal ?? 0;
        var afterId = after?.Id ?? Guid.Empty;

        // Vectors are computed at query time: sections and documents have no stored tsvector column (ADR 0029).
        // A path is split on punctuation first, because the default parser keeps "docs/a/b.md" as one token.
        var rows = await db.Database
            .SqlQuery<HitRow>(
                $"""
                 WITH q AS (SELECT to_tsquery('simple', {tsQuery}) AS q),
                 hits AS (
                   SELECT 0 AS "SourceOrdinal", d."Id", d."Id" AS "DocumentId", NULL::uuid AS "SectionId",
                          d."RepositoryId", d."Version", d."SourcePath" AS "Title", d."SourcePath" AS "Path",
                          d."SourcePath" AS "Snippet", 1 AS "StartLine", 1 AS "EndLine",
                          (ts_rank(v.pt, q.q)::float8 * {RankingWeights.DocumentPath})::real AS "Score",
                          'path'::text AS "MatchedField"
                   FROM documents d
                   CROSS JOIN q
                   CROSS JOIN LATERAL (SELECT to_tsvector('simple', regexp_replace(d."SourcePath", '[^A-Za-z0-9]+', ' ', 'g')) AS pt) v
                   WHERE d."WorkspaceId" = {ws.Value} AND d."IsActive"
                     AND ({!hasRepo} OR d."RepositoryId" = {repoId})
                     AND v.pt @@ q.q
                   UNION ALL
                   SELECT 1, s."Id", s."DocumentId", s."Id", s."RepositoryId", s."Version", s."Title", s."SourcePath",
                          COALESCE(NULLIF(left(s."Text", 240), ''), s."Title"), s."StartLine", s."EndLine",
                          GREATEST(
                            CASE WHEN v.tt @@ q.q THEN ts_rank(v.tt, q.q)::float8 * {RankingWeights.SectionTitle} ELSE 0 END,
                            CASE WHEN v.bt @@ q.q THEN ts_rank(v.bt, q.q)::float8 * {RankingWeights.SectionBody} ELSE 0 END)::real,
                          CASE WHEN v.tt @@ q.q
                                AND (NOT v.bt @@ q.q OR ts_rank(v.tt, q.q) * {RankingWeights.SectionTitle} >= ts_rank(v.bt, q.q) * {RankingWeights.SectionBody})
                               THEN 'title' ELSE 'body' END
                   FROM sections s
                   INNER JOIN documents d ON d."Id" = s."DocumentId" AND d."WorkspaceId" = {ws.Value} AND d."IsActive"
                   CROSS JOIN q
                   CROSS JOIN LATERAL (
                     SELECT to_tsvector('simple', s."Title") AS tt, to_tsvector('simple', s."Text") AS bt) v
                   WHERE s."WorkspaceId" = {ws.Value}
                     AND ({!hasRepo} OR s."RepositoryId" = {repoId})
                     AND (v.tt @@ q.q OR v.bt @@ q.q)
                 )
                 SELECT h."SourceOrdinal", h."Id", h."DocumentId", h."SectionId", h."RepositoryId", h."Version", h."Title",
                        h."Path", h."Snippet", h."StartLine", h."EndLine", h."Score", h."MatchedField"
                 FROM hits h
                 WHERE {!hasAfter}
                    OR h."Score" < {afterScore}
                    OR (h."Score" = {afterScore} AND h."SourceOrdinal" > {afterOrdinal})
                    OR (h."Score" = {afterScore} AND h."SourceOrdinal" = {afterOrdinal} AND h."Id" > {afterId})
                 ORDER BY h."Score" DESC, h."SourceOrdinal", h."Id"
                 LIMIT {take}
                 """)
            .ToListAsync(ct);

        return rows
            .Select(r => new DocumentHitRow(
                (DocumentSourceType)r.SourceOrdinal,
                r.Id,
                r.DocumentId,
                r.SectionId,
                new RepositoryId(r.RepositoryId),
                r.Version,
                r.Title,
                r.Path,
                r.Snippet,
                r.StartLine,
                r.EndLine,
                r.Score,
                r.MatchedField))
            .ToList();
    }

    // Sections of an inactive document stay in the table; they must not be readable.
    private IQueryable<Section> ActiveSections(WorkspaceId ws) =>
        db.Sections.AsNoTracking()
            .Where(s => s.WorkspaceId == ws
                        && db.Documents.Any(d => d.Id == s.DocumentId && d.WorkspaceId == ws && d.IsActive));

    private static DocumentRow ToRow(Document d) =>
        new(d.Id, d.RepositoryId, d.SourcePath, d.ContentHash, d.Version, d.Origin);

    private static SectionRow ToRow(Section s) =>
        new(s.Id, s.DocumentId, s.RepositoryId, s.SourcePath, s.Version, s.Ordinal, s.Level, s.Title, s.Text, s.StartLine, s.EndLine, s.Origin);

    private sealed record HitRow(
        int SourceOrdinal,
        Guid Id,
        Guid DocumentId,
        Guid? SectionId,
        Guid RepositoryId,
        int Version,
        string Title,
        string Path,
        string Snippet,
        int StartLine,
        int EndLine,
        float Score,
        string MatchedField);
}
