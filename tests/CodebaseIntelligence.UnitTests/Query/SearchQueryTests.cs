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
}
