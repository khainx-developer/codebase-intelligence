using System.Text.Json;
using CodebaseIntelligence.Connectors.Jira;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class AdfTextConverterTests
{
    [Fact]
    public void Rich_document_converts_to_the_exact_plain_text()
    {
        var text = AdfTextConverter.ToText(JiraFixtures.Json("adf-rich.json"));

        Assert.Equal(
            "Overview\n" +
            "See the docs (https://example.com/docs) and ask @Ada.\n" +
            "- First\n" +
            "- Second\n" +
            "1. One\n" +
            "2. Two\n" +
            "var x = 1;\n" +
            "return x;",
            text);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"type\":\"doc\",\"version\":1,\"content\":[]}")]
    [InlineData("\"not an object\"")]
    public void Empty_or_unexpected_input_yields_empty_string(string json)
    {
        Assert.Equal(string.Empty, AdfTextConverter.ToText(JsonDocument.Parse(json).RootElement));
    }

    [Fact]
    public void Missing_value_yields_empty_string()
    {
        Assert.Equal(string.Empty, AdfTextConverter.ToText(null));
    }

    [Fact]
    public void Nested_list_items_are_indented_under_their_marker()
    {
        const string json = """
        {"type":"doc","content":[{"type":"bulletList","content":[
          {"type":"listItem","content":[
            {"type":"paragraph","content":[{"type":"text","text":"Parent"}]},
            {"type":"bulletList","content":[{"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"Child"}]}]}]}]}]}]}
        """;

        Assert.Equal("- Parent\n  - Child", AdfTextConverter.ToText(JsonDocument.Parse(json).RootElement));
    }
}
