using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Connectors.Documents;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class MarkdownSectionSplitterTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Documents", "splitter", name);

    private static IReadOnlyList<SectionSnapshot> Split(params string[] lines) =>
        MarkdownSectionSplitter.Split(string.Join('\n', lines) + "\n");

    [Fact]
    public void Fixture_file_yields_the_recorded_sections()
    {
        var markdownPath = FixturePath("sample.md");
        var expectedPath = FixturePath("sample.expected.json");
        Assert.True(File.Exists(markdownPath), $"Missing fixture {markdownPath}");
        Assert.True(File.Exists(expectedPath), $"Missing expected file {expectedPath}");

        // The checkout may convert line endings, so go through the same normalisation as the connector.
        Assert.True(DocumentHasher.TryNormalize(File.ReadAllBytes(markdownPath), out var text));
        var expected = JsonSerializer.Deserialize<List<SectionSnapshot>>(File.ReadAllText(expectedPath), JsonOptions);
        Assert.NotNull(expected);
        Assert.NotEmpty(expected);

        var actual = MarkdownSectionSplitter.Split(text);

        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Ordinal, actual[i].Ordinal);
            Assert.Equal(expected[i].ParentOrdinal, actual[i].ParentOrdinal);
            Assert.Equal(expected[i].Level, actual[i].Level);
            Assert.Equal(expected[i].Title, actual[i].Title);
            Assert.Equal(expected[i].Text, actual[i].Text);
            Assert.Equal(expected[i].StartLine, actual[i].StartLine);
            Assert.Equal(expected[i].EndLine, actual[i].EndLine);
        }
    }

    [Fact]
    public void Nested_headings_get_parent_ordinals_from_the_level_stack()
    {
        var sections = Split(
            "# A",
            "## B",
            "### C",
            "## D",
            "# E",
            "### F");

        Assert.Equal(["A", "B", "C", "D", "E", "F"], sections.Select(s => s.Title));
        Assert.Equal([0, 1, 2, 3, 4, 5], sections.Select(s => s.Ordinal));
        Assert.Equal([1, 2, 3, 2, 1, 3], sections.Select(s => s.Level));
        Assert.Equal([(int?)null, 0, 1, 0, null, 4], sections.Select(s => s.ParentOrdinal));
    }

    [Fact]
    public void Duplicate_titles_are_kept_with_distinct_ordinals()
    {
        var sections = Split(
            "# Notes",
            "first",
            "# Notes",
            "second");

        Assert.Equal(2, sections.Count);
        Assert.All(sections, s => Assert.Equal("Notes", s.Title));
        Assert.Equal([0, 1], sections.Select(s => s.Ordinal));
        Assert.Equal(["first", "second"], sections.Select(s => s.Text));
    }

    [Fact]
    public void Setext_headings_are_plain_text()
    {
        var sections = Split(
            "Title",
            "=====",
            "",
            "Subtitle",
            "--------",
            "",
            "body");

        var section = Assert.Single(sections);
        Assert.Equal(0, section.Level);
        Assert.Equal("", section.Title);
        Assert.Equal("Title\n=====\n\nSubtitle\n--------\n\nbody", section.Text);
    }

    [Fact]
    public void Closing_hashes_are_trimmed_from_the_title()
    {
        var sections = Split(
            "# Closed #",
            "## Many ###   ",
            "### C#",
            "#### #",
            "##   Spaced   ");

        Assert.Equal(["Closed", "Many", "C#", "", "Spaced"], sections.Select(s => s.Title));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t\n\n")]
    public void Empty_file_yields_zero_sections(string text)
    {
        Assert.Empty(MarkdownSectionSplitter.Split(text));
    }

    [Fact]
    public void File_without_headings_yields_one_root_section()
    {
        var sections = Split("Just some prose.", "", "A second paragraph.");

        var root = Assert.Single(sections);
        Assert.Equal(0, root.Ordinal);
        Assert.Equal(0, root.Level);
        Assert.Equal("", root.Title);
        Assert.Null(root.ParentOrdinal);
        Assert.Equal("Just some prose.\n\nA second paragraph.", root.Text);
        Assert.Equal(1, root.StartLine);
        Assert.Equal(3, root.EndLine);
    }

    [Fact]
    public void Text_before_first_heading_becomes_a_root_section_parent_of_top_level_headings()
    {
        var sections = Split(
            "Preamble.",
            "",
            "# A",
            "body",
            "# B");

        Assert.Equal(3, sections.Count);
        Assert.Equal((0, null, 0, "Preamble."), (sections[0].Ordinal, sections[0].ParentOrdinal, sections[0].Level, sections[0].Text));
        Assert.Equal((1, 0, "A"), (sections[1].Ordinal, sections[1].ParentOrdinal, sections[1].Title));
        Assert.Equal((2, 0, "B"), (sections[2].Ordinal, sections[2].ParentOrdinal, sections[2].Title));
        Assert.Equal((1, 2), (sections[0].StartLine, sections[0].EndLine));
        Assert.Equal((3, 4), (sections[1].StartLine, sections[1].EndLine));
        Assert.Equal((5, 5), (sections[2].StartLine, sections[2].EndLine));
    }

    [Fact]
    public void Whitespace_before_first_heading_emits_no_root_section()
    {
        var sections = Split("", "   ", "", "# A", "body");

        var section = Assert.Single(sections);
        Assert.Equal(0, section.Ordinal);
        Assert.Equal("A", section.Title);
        Assert.Null(section.ParentOrdinal);
        Assert.Equal(4, section.StartLine);
        Assert.Equal(5, section.EndLine);
    }

    [Fact]
    public void Heading_like_lines_in_fenced_code_do_not_start_a_section()
    {
        // Backtick fence.
        var backtick = Split("# Top", "```bash", "# comment", "```", "after");
        var backtickTop = Assert.Single(backtick);
        Assert.Equal("```bash\n# comment\n```\nafter", backtickTop.Text);

        // Tilde fence.
        var tilde = Split("# Top", "~~~", "## not a heading", "~~~", "after");
        var tildeTop = Assert.Single(tilde);
        Assert.Equal("~~~\n## not a heading\n~~~\nafter", tildeTop.Text);

        // A longer closing fence still closes.
        var longer = Split("# Top", "```", "# inside", "`````", "# Real");
        Assert.Equal(["Top", "Real"], longer.Select(s => s.Title));
        Assert.Equal("```\n# inside\n`````", longer[0].Text);

        // A shorter inner fence does not close a four-backtick block, and a different fence character does not either.
        var shorter = Split("# Top", "````", "```", "# inside", "```", "~~~~", "# still inside", "````", "# Real");
        Assert.Equal(["Top", "Real"], shorter.Select(s => s.Title));
        Assert.Equal(8, shorter[0].EndLine);
        Assert.Equal(9, shorter[1].StartLine);

        // An unclosed fence runs to the end of the file.
        var unclosed = Split("# Top", "```", "# inside", "## also inside");
        var unclosedTop = Assert.Single(unclosed);
        Assert.Equal("```\n# inside\n## also inside", unclosedTop.Text);
        Assert.Equal(4, unclosedTop.EndLine);
    }
}
