using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Chunking;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class MarkdownChunkerTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly FileId File = new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));

    [Fact]
    public void Chunk_without_headings_creates_single_document_section()
    {
        var file = new ChunkableFile(File, "docs/readme.md", "sha", "hash", SourceLanguage.Markdown);
        var content = "Intro line\nSecond line";

        var chunks = MarkdownChunker.Chunk(Workspace, Repository, 1, "sha", file, content, maxChars: 8000);

        Assert.Single(chunks);
        Assert.Equal(ChunkKind.DocSection, chunks[0].Kind);
        Assert.Null(chunks[0].HeadingPath);
        Assert.Contains("Intro line", chunks[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Chunk_splits_on_headings_and_builds_heading_path()
    {
        var file = new ChunkableFile(File, "docs/guide.md", "sha", "hash", SourceLanguage.Markdown);
        const string content = """
            preamble

            # Alpha
            alpha body

            ## Beta
            beta body
            """;

        var chunks = MarkdownChunker.Chunk(Workspace, Repository, 1, "sha", file, content, maxChars: 8000);

        Assert.True(chunks.Count >= 3);
        var beta = chunks.Single(c => c.HeadingPath?.Contains("Beta", StringComparison.Ordinal) == true);
        Assert.Equal("Alpha > Beta", beta.HeadingPath);
        Assert.Contains("beta body", beta.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Content_before_first_heading_is_kept_as_its_own_chunk()
    {
        var file = new ChunkableFile(File, "docs/guide.md", "sha", "hash", SourceLanguage.Markdown);
        const string content = """
            Intro text before any heading.

            # Alpha
            alpha body
            """;

        var chunks = MarkdownChunker.Chunk(Workspace, Repository, 1, "sha", file, content, maxChars: 8000);

        var preamble = Assert.Single(chunks, c => c.Text.Contains("Intro text", StringComparison.Ordinal));
        Assert.DoesNotContain("alpha body", preamble.Text, StringComparison.Ordinal);
        Assert.Null(preamble.HeadingPath);
    }
}
