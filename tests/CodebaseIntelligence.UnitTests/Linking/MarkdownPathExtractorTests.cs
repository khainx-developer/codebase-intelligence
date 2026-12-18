using CodebaseIntelligence.Application.Linking;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class MarkdownPathExtractorTests
{
    [Theory]
    [InlineData("See src/Orders/OrderService.cs for details", "src/Orders/OrderService.cs")]
    [InlineData("See `src/Orders/OrderService.cs`.", "src/Orders/OrderService.cs")]
    [InlineData("[the service](src/Orders/OrderService.cs)", "src/Orders/OrderService.cs")]
    [InlineData("[the service](src/Orders/OrderService.cs#L10)", "src/Orders/OrderService.cs")]
    [InlineData("see src/Orders/OrderService.cs:42", "src/Orders/OrderService.cs")]
    [InlineData("see src\\Orders\\OrderService.cs", "src/Orders/OrderService.cs")]
    [InlineData("see ./src/Orders/OrderService.cs", "src/Orders/OrderService.cs")]
    [InlineData("see /src/Orders/OrderService.cs", "src/Orders/OrderService.cs")]
    public void Normalizes_path_mentions(string text, string expected) =>
        Assert.Equal(expected, Assert.Single(MarkdownPathExtractor.Extract(text)).Path);

    [Theory]
    [InlineData("see https://example.com/docs/page.html")]
    [InlineData("see [x](http://example.com/a/b.cs)")]
    [InlineData("no slash OrderService.cs")]
    [InlineData("no extension src/Orders/OrderService")]
    [InlineData("symbol OrderService.Cancel")]
    [InlineData("parent ../secret/OrderService.cs")]
    [InlineData("version 1.2/3.4")]
    public void Ignores_non_paths(string text) => Assert.Empty(MarkdownPathExtractor.Extract(text));

    [Fact]
    public void Reports_one_based_lines_and_every_occurrence()
    {
        var found = MarkdownPathExtractor.Extract("intro\n`a/b.cs` and a/b.cs\n\nc/d.ts");

        Assert.Equal([("a/b.cs", 2), ("a/b.cs", 2), ("c/d.ts", 4)], found);
    }
}
