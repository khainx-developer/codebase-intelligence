using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Jira;

internal sealed class IssueReader(AppDbContext db) : IIssueReader
{
    public async Task<IssueRow?> GetByKeyAsync(WorkspaceId ws, string key, CancellationToken ct)
    {
        var issue = await db.Issues.AsNoTracking()
            .Where(i => i.WorkspaceId == ws && i.Key == key)
            .SingleOrDefaultAsync(ct);
        return issue is null ? null : ToRow(issue);
    }

    public async Task<IReadOnlyList<IssueRow>> GetByKeysAsync(WorkspaceId ws, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        var list = keys.ToArray();
        var rows = await db.Issues.AsNoTracking()
            .Where(i => i.WorkspaceId == ws && list.Contains(i.Key))
            .OrderBy(i => i.Key)
            .ToListAsync(ct);
        return rows.Select(ToRow).ToList();
    }

    public async Task<IReadOnlyList<IssueRow>> GetByIdsAsync(WorkspaceId ws, IReadOnlyCollection<IssueId> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var list = ids.ToArray();
        var rows = await db.Issues.AsNoTracking()
            .Where(i => i.WorkspaceId == ws && list.Contains(i.Id))
            .OrderBy(i => i.Key)
            .ToListAsync(ct);
        return rows.Select(ToRow).ToList();
    }

    public async Task<IReadOnlyList<AcceptanceCriterionRow>> GetCriteriaAsync(WorkspaceId ws, IssueId issue, CancellationToken ct)
    {
        var rows = await db.AcceptanceCriteria.AsNoTracking()
            .Where(c => c.WorkspaceId == ws && c.IssueId == issue)
            .OrderBy(c => c.Ordinal)
            .ToListAsync(ct);
        return rows.Select(c => new AcceptanceCriterionRow(c.Id, c.Ordinal, c.Text, c.Key, c.SourceUrl, c.FetchedVersion, c.Origin)).ToList();
    }

    public async Task<IReadOnlyList<IssueCommentRow>> GetCommentsAsync(WorkspaceId ws, IssueId issue, int take, CancellationToken ct)
    {
        var rows = await db.IssueComments.AsNoTracking()
            .Where(c => c.WorkspaceId == ws && c.IssueId == issue)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Take(take)
            .ToListAsync(ct);
        return rows.Select(c => new IssueCommentRow(c.Id, c.JiraCommentId, c.Author, c.CreatedAt, c.Body)).ToList();
    }

    public async Task<IReadOnlyList<RequirementHitRow>> SearchAsync(
        WorkspaceId ws,
        RequirementSearchFilter filter,
        string tsQuery,
        string? exactKey,
        RequirementCursor? after,
        int take,
        CancellationToken ct)
    {
        var hasProject = filter.ProjectKey is not null;
        var project = filter.ProjectKey ?? string.Empty;
        var hasStatus = filter.Status is not null;
        var status = filter.Status ?? string.Empty;
        var hasKey = exactKey is not null;
        var key = exactKey ?? string.Empty;
        var hasAfter = after is not null;
        var afterScore = after?.Score ?? 0f;
        var afterOrdinal = after?.SourceOrdinal ?? 0;
        var afterId = after?.Id ?? Guid.Empty;

        // Vectors are computed at query time: issues, criteria and comments have no stored tsvector column (ADR 0029).
        // Per issue only the best-scoring field is kept, so an issue appears once with the field that matched best.
        var rows = await db.Database
            .SqlQuery<HitRow>(
                $"""
                 WITH q AS (SELECT to_tsquery('simple', {tsQuery}) AS q),
                 issue_hits AS (
                   SELECT i."Id", i."Key", i."Summary", f."Field", f."Snippet", f."Score",
                          ROW_NUMBER() OVER (PARTITION BY i."Id" ORDER BY f."Score" DESC, f."Field") AS rn
                   FROM issues i
                   CROSS JOIN q
                   CROSS JOIN LATERAL (
                     SELECT 'key'::text AS "Field", left(i."Summary", 240) AS "Snippet", {RankingWeights.IssueKeyExact}::float8 AS "Score"
                       WHERE {hasKey} AND i."Key" = {key}
                     UNION ALL
                     SELECT 'summary', left(i."Summary", 240), ts_rank(to_tsvector('simple', i."Summary"), q.q)::float8 * {RankingWeights.IssueSummary}
                       WHERE to_tsvector('simple', i."Summary") @@ q.q
                     UNION ALL
                     SELECT 'description', left(i."Description", 240), ts_rank(to_tsvector('simple', i."Description"), q.q)::float8 * {RankingWeights.IssueDescription}
                       WHERE to_tsvector('simple', i."Description") @@ q.q
                     UNION ALL
                     SELECT 'comment', left(c."Body", 240), ts_rank(to_tsvector('simple', c."Body"), q.q)::float8 * {RankingWeights.IssueComment}
                       FROM issue_comments c
                       WHERE c."IssueId" = i."Id" AND c."WorkspaceId" = {ws.Value}
                         AND to_tsvector('simple', c."Body") @@ q.q
                   ) f
                   WHERE i."WorkspaceId" = {ws.Value}
                     AND ({!hasProject} OR i."ProjectKey" = {project})
                     AND ({!hasStatus} OR i."Status" = {status})
                 ),
                 hits AS (
                   SELECT 0 AS "SourceOrdinal", ih."Id", ih."Key" AS "IssueKey", ih."Summary" AS "Title", ih."Snippet",
                          ih."Score"::real AS "Score", ih."Field" AS "MatchedField"
                   FROM issue_hits ih
                   WHERE ih.rn = 1
                   UNION ALL
                   SELECT 1, ac."Id", i."Key", i."Summary", left(ac."Text", 240),
                          (ts_rank(to_tsvector('simple', ac."Text"), q.q)::float8 * {RankingWeights.AcceptanceCriterion})::real,
                          'acceptance_criterion'
                   FROM acceptance_criteria ac
                   INNER JOIN issues i ON i."Id" = ac."IssueId" AND i."WorkspaceId" = {ws.Value}
                   CROSS JOIN q
                   WHERE ac."WorkspaceId" = {ws.Value}
                     AND ({!hasProject} OR i."ProjectKey" = {project})
                     AND ({!hasStatus} OR i."Status" = {status})
                     AND to_tsvector('simple', ac."Text") @@ q.q
                 )
                 SELECT h."SourceOrdinal", h."Id", h."IssueKey", h."Title", h."Snippet", h."Score", h."MatchedField"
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
            .Select(r => new RequirementHitRow(
                (RequirementSourceType)r.SourceOrdinal,
                r.Id,
                r.IssueKey,
                r.Title,
                r.Snippet,
                r.Score,
                r.MatchedField))
            .ToList();
    }

    private static IssueRow ToRow(Issue i) =>
        new(i.Id, i.Key, i.ProjectKey, i.IssueType, i.Status, i.Summary, i.Description, i.SourceUrl, i.FetchedVersion, i.Origin);

    private sealed record HitRow(int SourceOrdinal, Guid Id, string IssueKey, string Title, string Snippet, float Score, string MatchedField);
}
