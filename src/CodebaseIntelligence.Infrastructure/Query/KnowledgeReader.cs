using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace CodebaseIntelligence.Infrastructure.Query;

internal sealed class KnowledgeReader(AppDbContext db) : IKnowledgeReader
{
    public async Task<IReadOnlyList<SymbolRow>> FindByNameAsync(
        WorkspaceId ws,
        string? name,
        string? qualifiedName,
        SymbolFilter filter,
        SymbolSortKey? after,
        int take,
        CancellationToken ct)
    {
        var query = VisibleSymbols(ws);
        if (name is not null)
        {
            query = query.Where(s => s.Name == name);
        }

        if (qualifiedName is not null)
        {
            query = query.Where(s => s.QualifiedName == qualifiedName);
        }

        query = ApplySymbolFilter(query, filter);

        if (after is not null)
        {
            query = query.Where(s => s.Id.Value > after.Id.Value);
        }

        query = query.OrderBy(s => s.Id).Take(take);
        return await ProjectSymbolRows(query, ct);
    }

    public async Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(
        WorkspaceId ws,
        string tsQuery,
        SymbolFilter filter,
        RankKey? after,
        int take,
        CancellationToken ct)
    {
        var hasRepo = filter.Repository is not null;
        var repoId = filter.Repository?.Value ?? Guid.Empty;
        var hasKind = filter.Kind is not null;
        var kind = filter.Kind?.ToString() ?? string.Empty;
        var hasLang = filter.Language is not null;
        var lang = filter.Language?.ToString() ?? string.Empty;
        var hasAfter = after is not null;
        var afterRank = after?.Rank ?? 0f;
        var afterId = after?.Id.Value ?? Guid.Empty;

        var rankedIds = await db.Database
            .SqlQuery<RankedIdRow>(
                $"""
                 SELECT s."Id" AS "SymbolId",
                        ts_rank_cd(s."SearchVector", to_tsquery('simple', {tsQuery}))::real AS "Rank"
                 FROM symbols s
                 INNER JOIN knowledge_versions kv ON kv."RepositoryId" = s."RepositoryId"
                   AND kv."WorkspaceId" = {ws.Value}
                   AND kv."Status" = 'Published'
                 WHERE s."WorkspaceId" = {ws.Value}
                   AND s."ValidFromVersion" <= kv."Number"
                   AND (s."ValidToVersion" IS NULL OR s."ValidToVersion" > kv."Number")
                   AND s."SearchVector" @@ to_tsquery('simple', {tsQuery})
                   AND ({!hasRepo} OR s."RepositoryId" = {repoId})
                   AND ({!hasKind} OR s."Kind" = {kind})
                   AND ({!hasLang} OR s."Language" = {lang})
                   AND (
                     {!hasAfter}
                     OR ts_rank_cd(s."SearchVector", to_tsquery('simple', {tsQuery})) < {afterRank}
                     OR (
                       ts_rank_cd(s."SearchVector", to_tsquery('simple', {tsQuery})) = {afterRank}
                       AND s."Id" > {afterId}
                     )
                   )
                 ORDER BY "Rank" DESC, s."Id"
                 LIMIT {take}
                 """)
            .ToListAsync(ct);

        if (rankedIds.Count == 0)
        {
            return [];
        }

        var ids = rankedIds.Select(r => new SymbolId(r.SymbolId)).ToList();
        var symbols = await VisibleSymbols(ws).Where(s => ids.Contains(s.Id)).ToListAsync(ct);
        var fileMap = await LoadFilePaths(symbols, ct);
        var byId = symbols.ToDictionary(s => s.Id);
        var rows = new List<RankedSymbolRow>();
        foreach (var r in rankedIds)
        {
            if (!byId.TryGetValue(new SymbolId(r.SymbolId), out var sym))
            {
                continue;
            }

            fileMap.TryGetValue(sym.FileId, out var path);
            rows.Add(new RankedSymbolRow(ToSymbolRow(sym, path), r.Rank));
        }

        return rows;
    }

    public async Task<IReadOnlyList<FileRow>> FindFilesAsync(
        WorkspaceId ws,
        string? tsQuery,
        FileFilter filter,
        FileSortKey? after,
        int take,
        CancellationToken ct)
    {
        var query = VisibleFiles(ws);
        if (filter.Repository is { } repo)
        {
            query = query.Where(f => f.RepositoryId == repo);
        }

        if (filter.Language is { } languageFilter)
        {
            query = query.Where(f => f.Language == languageFilter);
        }

        if (tsQuery is not null)
        {
            var hasRepo = filter.Repository is not null;
            var repoId = filter.Repository?.Value ?? Guid.Empty;
            var hasLang = filter.Language is not null;
            var langFilter = filter.Language?.ToString() ?? string.Empty;
            var hasAfter = after is not null;
            var afterId = after?.Id.Value ?? Guid.Empty;

            var ranked = await db.Database
                .SqlQuery<FileIdRow>(
                    $"""
                     SELECT f."Id" AS "FileId"
                     FROM files f
                     INNER JOIN knowledge_versions kv ON kv."RepositoryId" = f."RepositoryId"
                       AND kv."WorkspaceId" = {ws.Value}
                       AND kv."Status" = 'Published'
                     WHERE f."WorkspaceId" = {ws.Value}
                       AND f."ValidFromVersion" <= kv."Number"
                       AND (f."ValidToVersion" IS NULL OR f."ValidToVersion" > kv."Number")
                       AND f."SearchVector" @@ to_tsquery('simple', {tsQuery})
                       AND ({!hasRepo} OR f."RepositoryId" = {repoId})
                       AND ({!hasLang} OR f."Language" = {langFilter})
                       AND ({!hasAfter} OR f."Id" > {afterId})
                     ORDER BY f."Id"
                     LIMIT {take}
                     """)
                .ToListAsync(ct);

            var ids = ranked.Select(r => new FileId(r.FileId)).ToList();
            var files = await VisibleFiles(ws).Where(f => ids.Contains(f.Id)).ToListAsync(ct);
            var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            return files.OrderBy(f => order[f.Id]).Select(f => new FileRow(f.Id, f.RepositoryId, f.Path, f.Language, f.CommitSha)).ToList();
        }

        if (after is not null)
        {
            query = query.Where(f => f.Id.Value > after.Id.Value);
        }

        var plainFiles = await query.OrderBy(f => f.Id).Take(take).ToListAsync(ct);
        return plainFiles.Select(f => new FileRow(f.Id, f.RepositoryId, f.Path, f.Language, f.CommitSha)).ToList();
    }

    public async Task<IReadOnlyList<SymbolHit>> FindExactAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string identifier,
        int limit,
        CancellationToken ct)
    {
        var query = VisibleSymbols(ws);
        query = ApplyChunkScope(query, scope);
        var suffix = identifier.StartsWith('.') ? identifier[1..] : null;
        if (suffix is not null)
        {
            var dotted = "." + suffix;
            query = query.Where(s => s.QualifiedName.EndsWith(dotted) || s.Name == suffix);
        }
        else
        {
            query = query.Where(s =>
                s.QualifiedName == identifier
                || s.Name == identifier
                || s.QualifiedName.EndsWith("." + identifier));
        }

        var symbols = await query.OrderBy(s => s.QualifiedName == identifier ? 0 : 1).Take(limit).ToListAsync(ct);
        var fileMap = await LoadFilePaths(symbols, ct);
        var versions = await PublishedVersions(ws, ct);
        return symbols.Select((s, i) =>
        {
            fileMap.TryGetValue(s.FileId, out var file);
            versions.TryGetValue(s.RepositoryId, out var ver);
            return new SymbolHit(
                s.Id,
                s.RepositoryId,
                s.Name,
                s.QualifiedName,
                s.Kind,
                file.Path ?? string.Empty,
                file.CommitSha ?? s.Evidence.CommitSha,
                s.Evidence.StartLine,
                s.Evidence.EndLine,
                ver,
                limit - i);
        }).ToList();
    }

    public async Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string orQuery,
        int limit,
        CancellationToken ct)
    {
        var ranked = await SearchAsync(ws, orQuery, ToSymbolFilter(scope), null, limit, ct);
        var versions = await PublishedVersions(ws, ct);
        return ranked.Select(r =>
        {
            versions.TryGetValue(r.Row.RepositoryId, out var ver);
            return new SymbolHit(
                r.Row.Id,
                r.Row.RepositoryId,
                r.Row.Name,
                r.Row.QualifiedName,
                r.Row.Kind,
                r.Row.Path,
                r.Row.CommitSha,
                r.Row.StartLine,
                r.Row.EndLine,
                ver,
                r.Rank);
        }).ToList();
    }

    public async Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct)
    {
        var sym = await VisibleSymbols(ws).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sym is null)
        {
            return null;
        }

        var path = await db.Files.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.Id == sym.FileId)
            .Select(f => f.Path)
            .FirstOrDefaultAsync(ct);

        return ToDetailRow(sym, path);
    }

    private IQueryable<Symbol> VisibleSymbols(WorkspaceId ws) =>
        db.Symbols.IgnoreQueryFilters().Where(s =>
            s.WorkspaceId == ws
            && db.KnowledgeVersions.IgnoreQueryFilters().Any(kv =>
                kv.RepositoryId == s.RepositoryId
                && kv.WorkspaceId == ws
                && kv.Status == KnowledgeVersionStatus.Published
                && s.ValidFromVersion <= kv.Number
                && (s.ValidToVersion == null || s.ValidToVersion > kv.Number)));

    private IQueryable<SourceFile> VisibleFiles(WorkspaceId ws) =>
        db.Files.IgnoreQueryFilters().Where(f =>
            f.WorkspaceId == ws
            && db.KnowledgeVersions.IgnoreQueryFilters().Any(kv =>
                kv.RepositoryId == f.RepositoryId
                && kv.WorkspaceId == ws
                && kv.Status == KnowledgeVersionStatus.Published
                && f.ValidFromVersion <= kv.Number
                && (f.ValidToVersion == null || f.ValidToVersion > kv.Number)));

    private async Task<Dictionary<RepositoryId, long>> PublishedVersions(WorkspaceId ws, CancellationToken ct) =>
        await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(kv => kv.WorkspaceId == ws && kv.Status == KnowledgeVersionStatus.Published)
            .ToDictionaryAsync(kv => kv.RepositoryId, kv => (long)kv.Number, ct);

    private static SymbolFilter ToSymbolFilter(ChunkScope scope)
    {
        SymbolKind? kind = null;
        if (!string.IsNullOrEmpty(scope.Kind) && Enum.TryParse<SymbolKind>(scope.Kind, out var parsed))
        {
            kind = parsed;
        }

        SourceLanguage? lang = null;
        if (!string.IsNullOrEmpty(scope.Language) && Enum.TryParse<SourceLanguage>(scope.Language, out var lp))
        {
            lang = lp;
        }

        return new SymbolFilter(scope.Repository, kind, lang);
    }

    private static IQueryable<Symbol> ApplyChunkScope(IQueryable<Symbol> query, ChunkScope scope)
    {
        if (scope.Repository is { } repo)
        {
            query = query.Where(s => s.RepositoryId == repo);
        }

        if (!string.IsNullOrEmpty(scope.Kind) && Enum.TryParse<SymbolKind>(scope.Kind, out var kind))
        {
            query = query.Where(s => s.Kind == kind);
        }

        if (!string.IsNullOrEmpty(scope.Language) && Enum.TryParse<SourceLanguage>(scope.Language, out var lang))
        {
            query = query.Where(s => s.Language == lang);
        }

        return query;
    }

    private static IQueryable<Symbol> ApplySymbolFilter(IQueryable<Symbol> query, SymbolFilter filter)
    {
        if (filter.Repository is { } repo)
        {
            query = query.Where(s => s.RepositoryId == repo);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(s => s.Kind == kind);
        }

        if (filter.Language is { } lang)
        {
            query = query.Where(s => s.Language == lang);
        }

        return query;
    }

    private async Task<IReadOnlyList<SymbolRow>> ProjectSymbolRows(IQueryable<Symbol> query, CancellationToken ct)
    {
        var symbols = await query.ToListAsync(ct);
        var fileMap = await LoadFilePaths(symbols, ct);
        return symbols.Select(s =>
        {
            fileMap.TryGetValue(s.FileId, out var path);
            return ToSymbolRow(s, path);
        }).ToList();
    }

    private async Task<Dictionary<FileId, (string Path, string CommitSha)>> LoadFilePaths(
        IReadOnlyList<Symbol> symbols,
        CancellationToken ct)
    {
        var fileIds = symbols.Select(s => s.FileId).Distinct().ToList();
        return await db.Files.IgnoreQueryFilters().AsNoTracking()
            .Where(f => fileIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, f => (f.Path, f.CommitSha), ct);
    }

    private static SymbolRow ToSymbolRow(Symbol s, (string Path, string CommitSha)? file)
    {
        var path = file?.Path ?? string.Empty;
        var sha = file?.CommitSha ?? s.Evidence.CommitSha;
        return new SymbolRow(
            s.Id,
            s.Name,
            s.QualifiedName,
            s.Kind,
            s.Language,
            s.RepositoryId,
            s.FileId,
            path,
            sha,
            s.Evidence.StartLine,
            s.Evidence.EndLine);
    }

    private static SymbolDetailRow ToDetailRow(Symbol s, string? path) =>
        new(
            s.Id,
            s.Name,
            s.QualifiedName,
            s.Kind,
            s.Language,
            s.RepositoryId,
            s.FileId,
            path ?? string.Empty,
            s.Evidence.CommitSha,
            s.Evidence.StartLine,
            s.Evidence.EndLine,
            s.Signature,
            s.Accessibility,
            s.ParentId,
            s.ExtractionMethod,
            s.AnalyzerVersion);

    private sealed record RankedIdRow(Guid SymbolId, float Rank);

    private sealed record FileIdRow(Guid FileId);
}
