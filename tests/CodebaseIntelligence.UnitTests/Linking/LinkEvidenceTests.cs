using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class LinkEvidenceTests
{
    private static LinkEvidence Valid() =>
        new("repo-1", EntityKind.Commit, "abc123", null, "abc123", 1, 1, "PAY-1");

    [Fact]
    public void Validate_accepts_complete_evidence()
    {
        Valid().Validate();
        (Valid() with { StartLine = 12, EndLine = 14 }).Validate();
    }

    [Fact]
    public void Validate_rejects_empty_reference_empty_repo_and_bad_line_range()
    {
        Assert.Throws<ArgumentException>(() => (Valid() with { Reference = "" }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { Reference = "  " }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { Repository = "" }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { Repository = " " }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { StartLine = 0 }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { StartLine = -3, EndLine = 1 }).Validate());
        Assert.Throws<ArgumentException>(() => (Valid() with { StartLine = 5, EndLine = 4 }).Validate());
    }

    [Fact]
    public void Marker_for_a_commit_uses_kind_and_sha()
    {
        Assert.Equal("link:commit:abc123", Valid().ToMarker());
    }

    [Fact]
    public void Marker_for_a_document_uses_the_version()
    {
        var evidence = new LinkEvidence("repo-1", EntityKind.Section, "docs/a.md", 2, null, 12, 14, "PAY-9");

        Assert.Equal("link:section:@v2", evidence.ToMarker());
    }

    [Fact]
    public void Marker_is_at_most_64_characters_and_truncation_is_deterministic()
    {
        var longName = new string('x', 200);
        var evidence = new LinkEvidence("repo-1", EntityKind.Branch, longName, null, null, 1, 1, "PAY-1");

        var marker = evidence.ToMarker();

        Assert.Equal(64, marker.Length);
        Assert.StartsWith("link:branch:xxx", marker, StringComparison.Ordinal);
        Assert.Equal(marker, evidence.ToMarker());
    }

    [Fact]
    public void Marker_never_throws_even_for_invalid_evidence()
    {
        var evidence = new LinkEvidence("", EntityKind.PullRequest, "", null, null, 0, -1, null);

        Assert.True(evidence.ToMarker().Length <= 64);
    }
}
