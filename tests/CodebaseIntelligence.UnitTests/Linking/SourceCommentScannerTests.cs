using CodebaseIntelligence.Application.Linking;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class SourceCommentScannerTests
{
    [Fact]
    public void Line_comment_is_reported_on_its_own_line()
    {
        var lines = SourceCommentScanner.Scan("CSharp", "int a = 1; // PAY-1 note\n", 5);

        var line = Assert.Single(lines);
        Assert.Equal(5, line.Line);
        Assert.Equal("PAY-1 note", line.Text);
    }

    [Fact]
    public void Block_comment_yields_one_segment_per_physical_line()
    {
        var lines = SourceCommentScanner.Scan("TypeScript", "/* first PAY-1\n second */\nconst x = 1;", 1);

        Assert.Equal([(1, "first PAY-1"), (2, "second")], lines.Select(l => (l.Line, l.Text)));
    }

    [Fact]
    public void Double_slash_inside_a_string_is_not_a_comment()
    {
        var lines = SourceCommentScanner.Scan("CSharp", "var s = \"http://x PAY-1\"; // PAY-2\n", 1);

        Assert.Equal([(1, "PAY-2")], lines.Select(l => (l.Line, l.Text)));
    }

    [Fact]
    public void Csharp_verbatim_string_ends_at_its_quote_not_at_a_backslash()
    {
        var lines = SourceCommentScanner.Scan("CSharp", "var p = @\"C:\\\"; // PAY-3\n", 1);

        Assert.Equal([(1, "PAY-3")], lines.Select(l => (l.Line, l.Text)));
    }

    [Fact]
    public void Template_literal_text_is_not_a_comment_and_line_numbers_still_advance()
    {
        var lines = SourceCommentScanner.Scan("TypeScript", "const t = `a\n// PAY-9\n`; // PAY-4", 1);

        Assert.Equal([(3, "PAY-4")], lines.Select(l => (l.Line, l.Text)));
    }

    [Fact]
    public void Unterminated_string_ends_at_its_line()
    {
        var lines = SourceCommentScanner.Scan("JavaScript", "const s = \"abc\n// PAY-5\n", 1);

        Assert.Equal([(2, "PAY-5")], lines.Select(l => (l.Line, l.Text)));
    }

    [Fact]
    public void Languages_without_known_comment_syntax_yield_nothing()
    {
        Assert.Empty(SourceCommentScanner.Scan("Markdown", "# PAY-1 // not code", 1));
        Assert.Empty(SourceCommentScanner.Scan("Json", "{\"a\": \"// PAY-1\"}", 1));
    }
}
