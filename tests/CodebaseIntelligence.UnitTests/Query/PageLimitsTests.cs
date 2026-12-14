using CodebaseIntelligence.Application.Abstractions.Query;

namespace CodebaseIntelligence.UnitTests.Query;

public sealed class PageLimitsTests
{
    [Fact]
    public void Resolve_limit_null_defaults_to_50()
    {
        var (limit, warnings) = PageLimitHelper.Resolve(null);
        Assert.Equal(50, limit);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Resolve_limit_200_ok()
    {
        var (limit, warnings) = PageLimitHelper.Resolve(200);
        Assert.Equal(200, limit);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Resolve_limit_500_clamps_with_warning()
    {
        var (limit, warnings) = PageLimitHelper.Resolve(500);
        Assert.Equal(200, limit);
        Assert.Contains(PageLimitHelper.MaxLimitWarning, warnings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Resolve_limit_below_one_invalid(int limit)
    {
        var (resolved, _) = PageLimitHelper.Resolve(limit);
        Assert.Equal(-1, resolved);
    }
}
