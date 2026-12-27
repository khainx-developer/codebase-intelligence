using System.Globalization;
using System.Text;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Knowledge;

internal sealed class KnowledgeIndexStore(AppDbContext db, TimeProvider time) : IKnowledgeIndexStore
{
    public async Task<IReadOnlyList<RepositoryToIndex>> FindRepositoriesNeedingIndexAsync(CancellationToken ct)
    {
        var published = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(kv => kv.Status == KnowledgeVersionStatus.Published)
            .Select(kv => new { kv.WorkspaceId, kv.RepositoryId, kv.Number, kv.CommitSha })
            .ToListAsync(ct);

        var lastSeen = await db.SourceChunks.IgnoreQueryFilters()
            .GroupBy(c => c.RepositoryId)
            .Select(g => new { RepositoryId = g.Key, LastSeen = g.Max(c => c.LastSeenVersion) })
            .ToListAsync(ct);
        var lastMap = lastSeen.ToDictionary(x => x.RepositoryId, x => x.LastSeen);

        return published
            .Where(p => !lastMap.TryGetValue(p.RepositoryId, out var seen) || seen < p.Number)
            .Select(p => new RepositoryToIndex(p.WorkspaceId, p.RepositoryId, p.Number, p.CommitSha))
            .ToList();
    }

    public async Task<IReadOnlyList<ChunkableSymbol>> GetChunkableSymbolsAsync(RepositoryId repo, long publishedVersion, CancellationToken ct)
    {
        var rows = await VisibleSymbols(repo, publishedVersion)
            .Join(
                db.Files.IgnoreQueryFilters().Where(f => f.RepositoryId == repo),
                s => s.FileId,
                f => f.Id,
                (s, f) => new { s, f })
            .ToListAsync(ct);

        return rows.Select(r => new ChunkableSymbol(
            r.s.Id,
            r.s.Kind,
            r.s.Name,
            r.s.QualifiedName,
            r.s.FileId,
            r.f.Path,
            r.s.Evidence.CommitSha,
            r.s.Evidence.StartLine,
            r.s.Evidence.EndLine,
            r.f.ArtifactSha256,
            r.f.Language)).ToList();
    }

    public async Task<IReadOnlyList<ChunkableFile>> GetMarkdownFilesAsync(RepositoryId repo, long publishedVersion, CancellationToken ct)
    {
        var files = await db.Files.IgnoreQueryFilters()
            .Where(f => f.RepositoryId == repo
                        && f.Language == SourceLanguage.Markdown
                        && f.ValidFromVersion <= publishedVersion
                        && (f.ValidToVersion == null || f.ValidToVersion > publishedVersion))
            .Select(f => new ChunkableFile(f.Id, f.Path, f.CommitSha, f.ArtifactSha256, f.Language))
            .ToListAsync(ct);
        return files;
    }

    public async Task UpsertChunksAsync(RepositoryId repo, long version, IReadOnlyList<SourceChunk> chunks, CancellationToken ct)
    {
        // Chunk IDs are deterministic across versions, so a chunk that was closed and is produced again
        // already has a primary key in the table. It must be reopened, not inserted a second time.
        // The reads and inserts in this method are not under a lock, so this assumes one indexing run
        // per repository at a time. Two concurrent runs could both see a chunk as absent and insert it;
        // the second insert then fails on the primary key, so the run errors rather than writing a duplicate.
        var incomingIds = chunks.Select(c => c.Id).ToList();
        var openRows = await db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repo && c.ValidToVersion == null)
            .ToListAsync(ct);
        var closedMatches = await db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repo && c.ValidToVersion != null && incomingIds.Contains(c.Id))
            .ToListAsync(ct);
        var existing = openRows.Concat(closedMatches).ToDictionary(e => e.Id);
        var incoming = incomingIds.ToHashSet();
        foreach (var row in openRows.Where(e => !incoming.Contains(e.Id)))
        {
            row.ValidToVersion = version;
        }

        foreach (var chunk in chunks)
        {
            if (!existing.TryGetValue(chunk.Id, out var row))
            {
                db.SourceChunks.Add(chunk);
                continue;
            }

            if (row.ValidToVersion is not null)
            {
                row.ValidFromVersion = version;
            }

            row.SymbolId = chunk.SymbolId;
            row.FileId = chunk.FileId;
            row.Path = chunk.Path;
            row.Language = chunk.Language;
            row.CommitSha = chunk.CommitSha;
            row.Text = chunk.Text;
            row.ContentHash = chunk.ContentHash;
            row.TokenEstimate = chunk.TokenEstimate;
            row.StartLine = chunk.StartLine;
            row.EndLine = chunk.EndLine;
            row.PartIndex = chunk.PartIndex;
            row.HeadingPath = chunk.HeadingPath;
            row.LastSeenVersion = version;
            row.ValidToVersion = null;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ChunkId>> FindChunksNeedingEmbeddingAsync(RepositoryId repo, string model, CancellationToken ct)
    {
        var chunks = await db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repo && c.ValidToVersion == null && c.EndLine >= c.StartLine && c.Text.Trim() != "")
            .Select(c => new { c.Id, c.ContentHash })
            .ToListAsync(ct);
        var embeddings = await db.ChunkEmbeddings.IgnoreQueryFilters()
            .Where(e => e.RepositoryId == repo && e.Model == model)
            .Select(e => new { e.ChunkId, e.ContentHash })
            .ToListAsync(ct);
        var embedMap = embeddings.ToDictionary(e => e.ChunkId, e => e.ContentHash);
        return chunks
            .Where(c => !embedMap.TryGetValue(c.Id, out var hash) || hash != c.ContentHash)
            .Select(c => c.Id)
            .ToList();
    }

    public async Task<IReadOnlyList<RepositoryId>> FindRepositoriesNeedingEmbeddingAsync(string model, CancellationToken ct) =>
        await db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.ValidToVersion == null
                        && c.EndLine >= c.StartLine
                        && c.Text.Trim() != ""
                        && !db.ChunkEmbeddings.IgnoreQueryFilters()
                            .Any(e => e.ChunkId == c.Id && e.Model == model && e.ContentHash == c.ContentHash))
            .Select(c => c.RepositoryId)
            .Distinct()
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ChunkForEmbedding>> GetChunksForEmbeddingAsync(RepositoryId repo, IReadOnlyList<ChunkId> ids, CancellationToken ct) =>
        await db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repo && c.ValidToVersion == null && ids.Contains(c.Id))
            .Select(c => new ChunkForEmbedding(c.Id, c.WorkspaceId, c.RepositoryId, c.Text, c.ContentHash))
            .ToListAsync(ct);

    public async Task<int> UpsertEmbeddingsAsync(IReadOnlyList<ChunkEmbeddingWrite> rows, int dimension, string configuredModel, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return 0;
        }

        var skipped = 0;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var row in rows)
        {
            if (row.Vector.Length != dimension)
            {
                throw new ArgumentException($"Embedding vector dimension {row.Vector.Length} does not match required dimension {dimension}.");
            }

            // One row per ChunkId: only the configured model may write, so a stray writer cannot undo an upgrade.
            // The configured model may replace another model's vector; that is the upgrade path.
            if (!string.Equals(row.Model, configuredModel, StringComparison.Ordinal))
            {
                skipped++;
                continue;
            }

            var literal = ToVectorLiteral(row.Vector);
            await db.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO chunk_embeddings ("ChunkId", "WorkspaceId", "RepositoryId", "ContentHash", "Model", "Embedding", "CreatedAt")
                 VALUES ({row.ChunkId.Value}, {row.WorkspaceId.Value}, {row.RepositoryId.Value}, {row.ContentHash}, {row.Model}, CAST({literal} AS vector), {time.GetUtcNow()})
                 ON CONFLICT ("ChunkId") DO UPDATE SET
                   "ContentHash" = EXCLUDED."ContentHash",
                   "Model" = EXCLUDED."Model",
                   "Embedding" = EXCLUDED."Embedding",
                   "CreatedAt" = EXCLUDED."CreatedAt"
                 """,
                ct);
        }

        await tx.CommitAsync(ct);
        return skipped;
    }

    private IQueryable<Symbol> VisibleSymbols(RepositoryId repo, long publishedVersion) =>
        db.Symbols.IgnoreQueryFilters()
            .Where(s => s.RepositoryId == repo
                        && s.ValidFromVersion <= publishedVersion
                        && (s.ValidToVersion == null || s.ValidToVersion > publishedVersion));

    private static string ToVectorLiteral(float[] vector)
    {
        var sb = new StringBuilder("[");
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
}
