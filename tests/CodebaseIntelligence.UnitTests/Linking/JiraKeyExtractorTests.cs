using CodebaseIntelligence.Application.Linking;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class JiraKeyExtractorTests
{
    [Fact]
    public void Lowercase_pay_123_does_not_match() => Assert.Empty(JiraKeyExtractor.Extract("fix pay-123 and Pay-123"));

    [Theory]
    [InlineData("PAY-123 fix rounding", "PAY-123")]
    [InlineData("feature/PAY-456-refund", "PAY-456")]
    [InlineData("see (PAY-9).", "PAY-9")]
    [InlineData("[PAY-9]: done", "PAY-9")]
    [InlineData("AB2-17 and more", "AB2-17")]
    public void Matches_keys_at_token_boundaries(string text, string expected) =>
        Assert.Equal(expected, Assert.Single(JiraKeyExtractor.Extract(text)).Key);

    [Theory]
    [InlineData("x_PAY-1")]
    [InlineData("xPAY-1")]
    [InlineData("-PAY-1")]
    [InlineData("PAY-1a")]
    [InlineData("PAY-1_2")]
    [InlineData("PAY-")]
    [InlineData("P-1")]
    public void Does_not_match_inside_longer_tokens(string text) => Assert.Empty(JiraKeyExtractor.Extract(text));

    [Fact]
    public void Reports_one_based_lines_and_every_occurrence()
    {
        var found = JiraKeyExtractor.Extract("PAY-1 first\n\nsee PAY-2 and PAY-2\nlast PAY-3");

        Assert.Equal([("PAY-1", 1), ("PAY-2", 3), ("PAY-2", 3), ("PAY-3", 4)], found);
    }

    [Fact]
    public void Utf8_and_sha256_match_the_pattern_so_the_known_project_filter_can_drop_them() =>
        Assert.Equal(["UTF-8", "SHA-256"], JiraKeyExtractor.Extract("UTF-8 and SHA-256").Select(f => f.Key));

    [Fact]
    public void ProjectOf_returns_the_prefix() => Assert.Equal("AB2", JiraKeyExtractor.ProjectOf("AB2-17"));
}
