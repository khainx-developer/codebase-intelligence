using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Retrieval;

namespace CodebaseIntelligence.UnitTests.Retrieval;

public sealed class RankFusionTests
{
    private static readonly RepositoryId Repo = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    [Fact]
    public void Fuse_prefers_keys_that_appear_in_multiple_strategies()
    {
        var a = Hit("symbol:a", "A");
        var b = Hit("symbol:b", "B");
        var hits = new Dictionary<string, FusedHit>(StringComparer.Ordinal)
        {
            [a.Key] = a,
            [b.Key] = b,
        };
        var lists = new Dictionary<string, IReadOnlyList<RankedKey>>(StringComparer.Ordinal)
        {
            ["exact"] = [new("symbol:a", 1), new("symbol:b", 2)],
            ["fts"] = [new("symbol:a", 1)],
        };
        var weights = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["exact"] = RetrievalLimits.ExactWeight,
            ["fts"] = RetrievalLimits.ListWeight,
        };

        var fused = RankFusion.Fuse(lists, weights, RetrievalLimits.RrfK, hits);

        Assert.Equal("symbol:a", fused[0].Key);
        Assert.Contains("exact", fused[0].Strategies);
        Assert.Contains("fts", fused[0].Strategies);
        Assert.True(fused[0].Score > fused[1].Score);
    }

    private static FusedHit Hit(string key, string title) =>
        new(
            key,
            0,
            new SymbolId(Guid.NewGuid()),
            null,
            title,
            "snippet",
            new EvidenceRef(Repo, "sha", "p.cs", 1, 2),
            1,
            [],
            null);
}
