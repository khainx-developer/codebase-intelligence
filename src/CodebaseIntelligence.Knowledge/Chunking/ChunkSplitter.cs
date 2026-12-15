namespace CodebaseIntelligence.Knowledge.Chunking;

internal static class ChunkSplitter
{
    public static IEnumerable<(int PartIndex, int StartLine, int EndLine, string Text)> Split(
        int startLine,
        string[] lines,
        int maxChars)
    {
        if (lines.Length == 0)
        {
            yield return (0, startLine, startLine, string.Empty);
            yield break;
        }

        var partIndex = 0;
        var chunkStart = 0;
        var length = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var lineLen = lines[i].Length + (i < lines.Length - 1 ? 1 : 0);
            if (length > 0 && length + lineLen > maxChars)
            {
                yield return (partIndex, startLine + chunkStart, startLine + i - 1, Join(lines, chunkStart, i));
                partIndex++;
                chunkStart = i;
                length = 0;
            }

            length += lineLen;
        }

        yield return (partIndex, startLine + chunkStart, startLine + lines.Length - 1, Join(lines, chunkStart, lines.Length));
    }

    private static string Join(string[] lines, int from, int toExclusive)
    {
        if (from >= toExclusive)
        {
            return string.Empty;
        }

        return string.Join('\n', lines.AsSpan(from, toExclusive - from));
    }
}
