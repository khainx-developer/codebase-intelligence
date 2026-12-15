using CodebaseIntelligence.Application.Abstractions.Query;

namespace CodebaseIntelligence.UnitTests.Query;

public sealed class SearchQueryTests
{
    [Fact]
    public void TryParse_and_tsquery_for_two_tokens()
    {
        Assert.True(SearchQuery.TryParse("customer repository", out var q, out var error));
        Assert.Null(error);
        Assert.Equal(["customer", "repository"], q!.Tokens);
        Assert.Equal("customer & repository:*", q.ToTsQuery());
    }

    [Fact]
    public void TryParse_camelCase_tokenization()
    {
        Assert.True(SearchQuery.TryParse("CustomerRepository", out var q, out _));
        Assert.Contains("customer", q!.Tokens);
        Assert.Contains("repository", q.Tokens);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData(null)]
    public void TryParse_rejects_empty_or_punctuation(string? text)
    {
        Assert.False(SearchQuery.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryParse_rejects_too_many_tokens()
    {
        var text = string.Join(' ', Enumerable.Range(0, SearchQuery.MaxTokens + 1).Select(i => $"t{i}"));
        Assert.False(SearchQuery.TryParse(text, out _, out _));
    }

    [Fact]
    public void TryParseOr_strips_stop_words_and_builds_or_tsquery()
    {
        Assert.True(SearchQuery.TryParseOr("how does customer billing work", out var q, out var error));
        Assert.Null(error);
        Assert.Contains("customer", q!.Tokens);
        Assert.Contains("billing", q.Tokens);
        Assert.DoesNotContain("how", q.Tokens);
        Assert.Equal("does | customer | billing | work", q.ToOrTsQuery());
    }

    [Fact]
    public void ToTsQuery_and_or_differ_only_by_operator()
    {
        Assert.True(SearchQuery.TryParse("alpha beta", out var andQ, out _));
        Assert.True(SearchQuery.TryParseOr("alpha beta", out var orQ, out _));
        Assert.Equal("alpha & beta:*", andQ!.ToTsQuery());
        Assert.Equal("alpha | beta", orQ!.ToOrTsQuery());
    }
}
