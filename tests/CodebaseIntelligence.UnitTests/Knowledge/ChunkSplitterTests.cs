using CodebaseIntelligence.Knowledge.Chunking;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class ChunkSplitterTests
{
    [Fact]
    public void Split_empty_lines_yields_single_empty_part()
    {
        var parts = ChunkSplitter.Split(1, [], maxChars: 100).ToList();
        Assert.Single(parts);
        Assert.Equal(0, parts[0].PartIndex);
        Assert.Equal(string.Empty, parts[0].Text);
        Assert.Equal(1, parts[0].StartLine);
        Assert.Equal(1, parts[0].EndLine);
    }

    [Fact]
    public void Split_single_short_line_returns_one_part()
    {
        var parts = ChunkSplitter.Split(5, ["hello"], maxChars: 100).ToList();
        Assert.Single(parts);
        Assert.Equal("hello", parts[0].Text);
        Assert.Equal(5, parts[0].StartLine);
        Assert.Equal(5, parts[0].EndLine);
    }

    [Fact]
    public void Split_respects_max_chars_on_line_boundaries()
    {
        var lines = new[] { "aa", "bb", "cc", "dd" };
        var parts = ChunkSplitter.Split(1, lines, maxChars: 6).ToList();
        Assert.Equal(2, parts.Count);
        Assert.Equal("aa\nbb", parts[0].Text);
        Assert.Equal("cc\ndd", parts[1].Text);
    }
}
