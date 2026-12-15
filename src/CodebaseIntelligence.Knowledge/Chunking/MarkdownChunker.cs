using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Knowledge.Chunking;

public static class MarkdownChunker
{
    private static readonly Regex HeadingRegex = new(@"^(#{1,3})\s+(.+)$", RegexOptions.Compiled);

    public static IReadOnlyList<SourceChunk> Chunk(
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        long version,
        string commitSha,
        ChunkableFile file,
        string content,
        int maxChars)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n');
        var ranges = BuildSectionRanges(lines);
        var chunks = new List<SourceChunk>();
        foreach (var range in ranges)
        {
            var span = lines.AsSpan(range.Start, range.End - range.Start + 1).ToArray();
            var headingKey = range.HeadingPathKey;
            var pathKey = DeterministicId.NormalizePath(file.Path);
            foreach (var part in ChunkSplitter.Split(range.Start + 1, span, maxChars))
            {
                var text = part.Text;
                var chunkId = ChunkId.For(repositoryId, ChunkKind.DocSection, pathKey, headingKey, part.PartIndex);
                chunks.Add(new SourceChunk
                {
                    Id = chunkId,
                    WorkspaceId = workspaceId,
                    RepositoryId = repositoryId,
                    Kind = ChunkKind.DocSection,
                    SymbolId = null,
                    FileId = file.Id,
                    Path = file.Path,
                    Language = SourceLanguage.Markdown.ToString(),
                    HeadingPath = range.HeadingDisplay,
                    PartIndex = part.PartIndex,
                    StartLine = part.StartLine,
                    EndLine = part.EndLine,
                    CommitSha = commitSha,
                    Text = text,
                    ContentHash = SymbolChunker.Hash(text),
                    TokenEstimate = SymbolChunker.EstimateTokens(text),
                    ValidFromVersion = version,
                    ValidToVersion = null,
                    LastSeenVersion = version,
                });
            }
        }

        return chunks;
    }

    private static List<SectionRange> BuildSectionRanges(string[] lines)
    {
        var headings = new List<(int Line, int Level, string Title)>();
        for (var i = 0; i < lines.Length; i++)
        {
            var m = HeadingRegex.Match(lines[i]);
            if (m.Success)
            {
                headings.Add((i, m.Groups[1].Value.Length, m.Groups[2].Value.Trim()));
            }
        }

        if (headings.Count == 0)
        {
            return [new SectionRange(0, lines.Length - 1, "document", null)];
        }

        var ranges = new List<SectionRange>();
        if (headings[0].Line > 0)
        {
            ranges.Add(new SectionRange(0, headings[0].Line - 1, "preamble", null));
        }

        var pathStack = new List<(int Level, string Title)>();
        for (var h = 0; h < headings.Count; h++)
        {
            var (line, level, title) = headings[h];
            while (pathStack.Count > 0 && pathStack[^1].Level >= level)
            {
                pathStack.RemoveAt(pathStack.Count - 1);
            }

            pathStack.Add((level, title));
            var end = h + 1 < headings.Count ? headings[h + 1].Line - 1 : lines.Length - 1;
            var display = string.Join(" > ", pathStack.Select(p => p.Title));
            var key = string.Join('\u001f', pathStack.Select(p => p.Title));
            ranges.Add(new SectionRange(line, end, key, display));
        }

        return ranges;
    }

    private sealed record SectionRange(int Start, int End, string HeadingPathKey, string? HeadingDisplay);
}
