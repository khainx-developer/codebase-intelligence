using System.Globalization;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Query;

internal sealed class ChunkSearchStore(AppDbContext db) : IChunkSearchStore
{
    public async Task<IReadOnlyList<ChunkHit>> SearchFtsAsync(
        WorkspaceId ws,
        ChunkScope scope,
        string orQuery,
        int limit,
        CancellationToken ct)
    {
        var hasRepo = scope.Repository is not null;
        var repoId = scope.Repository?.Value ?? Guid.Empty;
        var hasKind = !string.IsNullOrEmpty(scope.Kind);
        var kind = ParseSymbolKind(scope.Kind);
        var hasLang = !string.IsNullOrEmpty(scope.Language);
        var lang = ParseLanguage(scope.Language);

        var rows = await db.Database.SqlQuery<ChunkRankRow>(
            $"""
             SELECT c."Id" AS "ChunkId",
                    c."SymbolId" AS "SymbolId",
                    c."RepositoryId" AS "RepositoryId",
                    c."Path" AS "Path",
                    c."CommitSha" AS "CommitSha",
                    c."StartLine" AS "StartLine",
                    c."EndLine" AS "EndLine",
                    LEFT(c."Text", 500) AS "Snippet",
                    kv."Number" AS "KnowledgeVersion",
                    ts_rank_cd(c."SearchVector", to_tsquery('simple', {orQuery}))::real AS "Rank"
             FROM source_chunks c
             INNER JOIN knowledge_versions kv ON kv."RepositoryId" = c."RepositoryId"
               AND kv."WorkspaceId" = {ws.Value}
               AND kv."Status" = 'Published'
             WHERE c."WorkspaceId" = {ws.Value}
               AND c."ValidFromVersion" <= kv."Number"
               AND (c."ValidToVersion" IS NULL OR c."ValidToVersion" > kv."Number")
               AND c."SearchVector" @@ to_tsquery('simple', {orQuery})
               AND ({!hasRepo} OR c."RepositoryId" = {repoId})
               AND ({!hasKind} OR EXISTS (SELECT 1 FROM symbols s WHERE s."Id" = c."SymbolId" AND s."Kind" = {kind}))
               AND ({!hasLang} OR c."Language" = {lang})
             ORDER BY "Rank" DESC, c."Id"
             LIMIT {limit}
             """)
            .ToListAsync(ct);

        return rows.Select(r => new ChunkHit(
            new ChunkId(r.ChunkId),
            r.SymbolId is null ? null : new SymbolId(r.SymbolId.Value),
            new RepositoryId(r.RepositoryId),
            r.Path,
            r.CommitSha,
            r.StartLine,
            r.EndLine,
            r.Snippet,
            r.KnowledgeVersion,
            r.Rank)).ToList();
    }

    public async Task<IReadOnlyList<ChunkHit>> SearchVectorAsync(
        WorkspaceId ws,
        ChunkScope scope,
        float[] query,
        string model,
        double minSimilarity,
        int limit,
        CancellationToken ct)
    {
        var literal = ToVectorLiteral(query);
        var hasRepo = scope.Repository is not null;
        var repoId = scope.Repository?.Value ?? Guid.Empty;
        var hasKind = !string.IsNullOrEmpty(scope.Kind);
        var kind = ParseSymbolKind(scope.Kind);
        var hasLang = !string.IsNullOrEmpty(scope.Language);
        var lang = ParseLanguage(scope.Language);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL hnsw.ef_search = 100", ct);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL hnsw.iterative_scan = relaxed_order", ct);

        var rows = await db.Database.SqlQuery<VectorChunkRow>(
            $"""
             SELECT c."Id" AS "ChunkId",
                    c."SymbolId" AS "SymbolId",
                    c."RepositoryId" AS "RepositoryId",
                    c."Path" AS "Path",
                    c."CommitSha" AS "CommitSha",
                    c."StartLine" AS "StartLine",
                    c."EndLine" AS "EndLine",
                    LEFT(c."Text", 500) AS "Snippet",
                    kv."Number" AS "KnowledgeVersion",
                    (1 - (e."Embedding" <=> CAST({literal} AS vector)))::real AS "Rank"
             FROM chunk_embeddings e
             INNER JOIN source_chunks c ON c."Id" = e."ChunkId"
             INNER JOIN knowledge_versions kv ON kv."RepositoryId" = c."RepositoryId"
               AND kv."WorkspaceId" = {ws.Value}
               AND kv."Status" = 'Published'
             WHERE e."WorkspaceId" = {ws.Value}
               AND e."Model" = {model}
               AND c."ValidFromVersion" <= kv."Number"
               AND (c."ValidToVersion" IS NULL OR c."ValidToVersion" > kv."Number")
               AND ({!hasRepo} OR c."RepositoryId" = {repoId})
               AND ({!hasKind} OR EXISTS (SELECT 1 FROM symbols s WHERE s."Id" = c."SymbolId" AND s."Kind" = {kind}))
               AND ({!hasLang} OR c."Language" = {lang})
               AND (1 - (e."Embedding" <=> CAST({literal} AS vector))) >= {minSimilarity}
             ORDER BY e."Embedding" <=> CAST({literal} AS vector)
             LIMIT {limit}
             """)
            .ToListAsync(ct);
        await tx.CommitAsync(ct);

        return rows.Select(r => new ChunkHit(
            new ChunkId(r.ChunkId),
            r.SymbolId is null ? null : new SymbolId(r.SymbolId.Value),
            new RepositoryId(r.RepositoryId),
            r.Path,
            r.CommitSha,
            r.StartLine,
            r.EndLine,
            r.Snippet,
            r.KnowledgeVersion,
            r.Rank)).ToList();
    }

    // Enums are stored as their names (Conventions.cs), so filters compare canonical enum names.
    // An unrecognised value matches nothing, so the filter cannot silently widen to all results.
    private static string ParseSymbolKind(string? value) =>
        Enum.TryParse<SymbolKind>(value, ignoreCase: true, out var kind) ? kind.ToString() : "unrecognised";

    private static string ParseLanguage(string? value) =>
        Enum.TryParse<SourceLanguage>(value, ignoreCase: true, out var language) ? language.ToString() : "unrecognised";

    private static string ToVectorLiteral(float[] vector)
    {
        var sb = new System.Text.StringBuilder("[");
        for (var i = 0; i < vector.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(vector[i].ToString("G9", CultureInfo.InvariantCulture));
        }

        sb.Append(']');
        return sb.ToString();
    }

    private sealed record ChunkRankRow(
        Guid ChunkId,
        Guid? SymbolId,
        Guid RepositoryId,
        string Path,
        string CommitSha,
        int StartLine,
        int EndLine,
        string Snippet,
        long KnowledgeVersion,
        float Rank);

    private sealed record VectorChunkRow(
        Guid ChunkId,
        Guid? SymbolId,
        Guid RepositoryId,
        string Path,
        string CommitSha,
        int StartLine,
        int EndLine,
        string Snippet,
        long KnowledgeVersion,
        float Rank);
}
