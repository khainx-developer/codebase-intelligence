using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Chunking;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class SymbolChunkerTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly FileId File = new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));
    private static readonly SymbolId ClassId = new(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"));

    [Fact]
    public void Symbol_longer_than_its_artifact_is_skipped_rather_than_chunked_with_wrong_provenance()
    {
        var symbols = new[] { Sym(ClassId, SymbolKind.Class, "Customer", 1, 5) };

        var chunks = SymbolChunker.Chunk(
            Workspace,
            Repository,
            version: 1,
            commitSha: "abc",
            symbols,
            _ => ["line1", "line2", "line3"],
            maxChars: 8000);

        Assert.Empty(chunks);
    }

    [Fact]
    public void Chunk_includes_supported_kinds_and_skips_namespace()
    {
        var symbols = new[]
        {
            Sym(ClassId, SymbolKind.Class, "Customer", 1, 3),
            Sym(new SymbolId(Guid.NewGuid()), SymbolKind.Namespace, "Ns", 1, 1),
        };

        var chunks = SymbolChunker.Chunk(
            Workspace,
            Repository,
            version: 1,
            commitSha: "abc",
            symbols,
            _ => ["line1", "line2", "line3"],
            maxChars: 8000);

        Assert.Single(chunks);
        Assert.Equal(ClassId, chunks[0].SymbolId);
        Assert.Equal(ChunkKind.Symbol, chunks[0].Kind);
        Assert.Equal("line1\nline2\nline3", chunks[0].Text);
        Assert.Equal(1, chunks[0].StartLine);
        Assert.Equal(3, chunks[0].EndLine);
    }

    [Fact]
    public void Chunk_splits_large_symbol_across_parts()
    {
        var longLine = new string('x', 40);
        var symbols = new[] { Sym(ClassId, SymbolKind.Method, "Run", 2, 4) };
        var fileLines = new[] { "skip", longLine, longLine, longLine };

        var chunks = SymbolChunker.Chunk(
            Workspace,
            Repository,
            1,
            "sha",
            symbols,
            _ => fileLines,
            maxChars: 45);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.Equal(ClassId, c.SymbolId));
        Assert.Equal(chunks.Select(c => c.PartIndex).OrderBy(i => i).ToArray(), Enumerable.Range(0, chunks.Count).ToArray());
    }

    private static ChunkableSymbol Sym(SymbolId id, SymbolKind kind, string name, int start, int end) =>
        new(id, kind, name, $"App.{name}", File, "src/App.cs", "sha", start, end, "filehash");
}
