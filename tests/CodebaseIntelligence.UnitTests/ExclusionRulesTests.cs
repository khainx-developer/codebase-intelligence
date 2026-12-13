using CodebaseIntelligence.Ingestion;

namespace CodebaseIntelligence.UnitTests;

public sealed class ExclusionRulesTests
{
    [Fact]
    public void Path_exclusions_match_ticket_fixture_paths()
    {
        Assert.Null(ExclusionRules.ReasonForPath("src/a.cs"));
        Assert.NotNull(ExclusionRules.ReasonForPath(".git/x"));
        Assert.NotNull(ExclusionRules.ReasonForPath("bin/y.dll"));
        Assert.NotNull(ExclusionRules.ReasonForPath("obj/z.cs"));
        Assert.NotNull(ExclusionRules.ReasonForPath("node_modules/m/index.js"));
        Assert.NotNull(ExclusionRules.ReasonForPath("src/bin/q.cs"));
    }

    [Fact]
    public void Size_at_limit_is_allowed()
    {
        Assert.Null(ExclusionRules.ReasonForSize(1_048_576, 1_048_576));
    }

    [Fact]
    public void Size_over_limit_is_excluded()
    {
        Assert.NotNull(ExclusionRules.ReasonForSize(1_048_577, 1_048_576));
    }
}
