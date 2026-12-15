using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Retrieval;

internal sealed class HybridRetriever(
    IKnowledgeReader knowledgeReader,
    IChunkSearchStore chunkSearch,
    IGraphReader graphReader,
    IEmbeddingProvider embeddingProvider)
{
    public async Task<(IReadOnlyList<FusedHit> Hits, IReadOnlyList<string> Warnings)> RetrieveAsync(
        WorkspaceId ws,
        string question,
        ChunkScope scope,
        int maxResults,
        int graphDepth,
        CancellationToken ct)
    {
        var warnings = new List<string>();
        var hitsByKey = new Dictionary<string, FusedHit>(StringComparer.Ordinal);
        var lists = new Dictionary<string, IReadOnlyList<RankedKey>>(StringComparer.Ordinal);
        var weights = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["exact"] = RetrievalLimits.ExactWeight,
            ["fts"] = RetrievalLimits.ListWeight,
            ["vector"] = RetrievalLimits.ListWeight,
            ["graph"] = RetrievalLimits.ListWeight,
        };

        var identifier = ExtractIdentifier(question);
        if (identifier is not null)
        {
            var exact = await knowledgeReader.FindExactAsync(ws, scope, identifier, maxResults, ct);
            lists["exact"] = ToRanked(exact.Select(h => KeyForSymbol(h.Id)).ToList());
            foreach (var h in exact)
            {
                RegisterSymbol(hitsByKey, h, "exact", null);
            }
        }

        if (SearchQuery.TryParseOr(question, out var orQuery, out _))
        {
            var ftsKeys = new List<string>();
            var ftsChunks = await chunkSearch.SearchFtsAsync(ws, scope, orQuery!.ToOrTsQuery(), maxResults, ct);
            foreach (var c in ftsChunks)
            {
                var key = c.SymbolId is { } sid ? KeyForSymbol(sid) : KeyForChunk(c.Id);
                ftsKeys.Add(key);
                RegisterChunk(hitsByKey, c, "fts", null);
            }

            var symOr = await knowledgeReader.SearchSymbolsAnyTermAsync(ws, scope, orQuery.ToOrTsQuery(), maxResults, ct);
            foreach (var s in symOr)
            {
                ftsKeys.Add(KeyForSymbol(s.Id));
                RegisterSymbol(hitsByKey, s, "fts", null);
            }

            lists["fts"] = ToRanked(ftsKeys.Distinct(StringComparer.Ordinal).ToList());
        }

        try
        {
            if (SearchQuery.TryParseOr(question, out var vecQuery, out _))
            {
                var vectors = await embeddingProvider.EmbedAsync([question], ct);
                var vectorHits = await chunkSearch.SearchVectorAsync(
                    ws,
                    scope,
                    vectors[0],
                    embeddingProvider.Model,
                    RetrievalLimits.MinVectorSimilarity,
                    maxResults,
                    ct);
                lists["vector"] = ToRanked(vectorHits.Select(c => c.SymbolId is { } sid ? KeyForSymbol(sid) : KeyForChunk(c.Id)).ToList());
                foreach (var c in vectorHits)
                {
                    RegisterChunk(hitsByKey, c, "vector", null);
                }
            }
        }
        catch (EmbeddingUnavailableException)
        {
            warnings.Add("Retrieval degraded: vector search unavailable; using exact and full-text only.");
        }

        var preliminary = RankFusion.Fuse(lists, weights, RetrievalLimits.RrfK, hitsByKey).Take(maxResults).ToList();
        var seeds = preliminary
            .Select(h => h.SymbolId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        if (seeds.Count > 0 && graphDepth > 0)
        {
            var neighbours = await graphReader.NeighboursAsync(ws, seeds, graphDepth, maxResults, ct);
            var graphKeys = new List<string>();
            foreach (var n in neighbours)
            {
                var key = KeyForSymbol(n.SymbolId);
                graphKeys.Add(key);
                RegisterNeighbour(hitsByKey, n);
            }

            lists["graph"] = ToRanked(graphKeys);
            preliminary = RankFusion.Fuse(lists, weights, RetrievalLimits.RrfK, hitsByKey).Take(maxResults).ToList();
        }

        return (preliminary, warnings);
    }

    private static string? ExtractIdentifier(string question)
    {
        var trimmed = question.Trim();
        if (trimmed.Contains('.') && trimmed.Split(' ').Length <= 3 && !trimmed.Contains('?'))
        {
            return trimmed;
        }

        return null;
    }

    private static List<RankedKey> ToRanked(IReadOnlyList<string> keys) =>
        keys.Select((k, i) => new RankedKey(k, i + 1)).ToList();

    private static string KeyForSymbol(SymbolId id) => "symbol:" + id.Value.ToString("D");
    private static string KeyForChunk(ChunkId id) => "chunk:" + id.Value.ToString("D");

    private static void RegisterSymbol(
        Dictionary<string, FusedHit> map,
        SymbolHit s,
        string strategy,
        string? graphRelation)
    {
        var key = KeyForSymbol(s.Id);
        if (map.ContainsKey(key))
        {
            return;
        }

        map[key] = new FusedHit(
            key,
            s.Rank,
            s.Id,
            null,
            s.QualifiedName,
            s.Name,
            new EvidenceRef(s.RepositoryId, s.CommitSha, s.Path, s.StartLine, s.EndLine),
            s.KnowledgeVersion,
            [strategy],
            graphRelation);
    }

    private static void RegisterChunk(Dictionary<string, FusedHit> map, ChunkHit c, string strategy, string? graphRelation)
    {
        var key = c.SymbolId is { } sid ? KeyForSymbol(sid) : KeyForChunk(c.Id);
        if (map.ContainsKey(key))
        {
            return;
        }

        map[key] = new FusedHit(
            key,
            c.Rank,
            c.SymbolId,
            c.Id,
            c.Path,
            c.Snippet,
            new EvidenceRef(c.RepositoryId, c.CommitSha, c.Path, c.StartLine, c.EndLine),
            c.KnowledgeVersion,
            [strategy],
            graphRelation);
    }

    private static void RegisterNeighbour(Dictionary<string, FusedHit> map, GraphNeighbour n)
    {
        var key = KeyForSymbol(n.SymbolId);
        if (map.ContainsKey(key))
        {
            return;
        }

        var rel = $"{n.Direction}:{n.RelationshipType}";
        map[key] = new FusedHit(
            key,
            0,
            n.SymbolId,
            null,
            n.QualifiedName,
            n.Name,
            new EvidenceRef(n.RepositoryId, n.CommitSha, n.Path, n.StartLine, n.EndLine),
            n.KnowledgeVersion,
            ["graph"],
            rel);
    }
}
