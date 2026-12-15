using CodebaseIntelligence.Application.Abstractions.Retrieval;

namespace CodebaseIntelligence.Retrieval;

internal static class RankFusion
{
    public static IReadOnlyList<FusedHit> Fuse(
        IReadOnlyDictionary<string, IReadOnlyList<RankedKey>> lists,
        IReadOnlyDictionary<string, double> weights,
        int k,
        IReadOnlyDictionary<string, FusedHit> hitsByKey)
    {
        var scores = new Dictionary<string, (double Score, HashSet<string> Strategies)>(StringComparer.Ordinal);
        foreach (var (strategy, keys) in lists)
        {
            var weight = weights.TryGetValue(strategy, out var w) ? w : RetrievalLimits.ListWeight;
            for (var i = 0; i < keys.Count; i++)
            {
                var key = keys[i].Key;
                var rrf = weight / (k + keys[i].Rank);
                if (!scores.TryGetValue(key, out var entry))
                {
                    entry = (0, new HashSet<string>(StringComparer.Ordinal));
                }

                entry.Score += rrf;
                entry.Strategies.Add(strategy);
                scores[key] = entry;
            }
        }

        return scores
            .OrderByDescending(s => s.Value.Score)
            .Select(s =>
            {
                var hit = hitsByKey[s.Key];
                return hit with
                {
                    Score = (float)s.Value.Score,
                    Strategies = s.Value.Strategies.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                };
            })
            .ToList();
    }
}
