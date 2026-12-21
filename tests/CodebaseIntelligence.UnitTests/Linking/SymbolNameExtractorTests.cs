using CodebaseIntelligence.Application.Linking;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class SymbolNameExtractorTests
{
    [Fact]
    public void Finds_pascal_case_names_with_their_line()
    {
        var found = SymbolNameExtractor.Extract("intro\nUse OrderService and PaymentGateway.\n");

        Assert.Equal([("OrderService", 2), ("PaymentGateway", 2)], found);
    }

    [Fact]
    public void Skips_short_lower_case_and_jira_like_words()
    {
        var found = SymbolNameExtractor.Extract("Use Pay and orderservice, PAY-1 and UTF8 text.");

        Assert.Empty(found);
    }

    [Fact]
    public void Does_not_match_a_name_that_starts_inside_a_longer_identifier()
    {
        var found = SymbolNameExtractor.Extract("myOrderService and x_OrderService");

        Assert.Empty(found);
    }
}
