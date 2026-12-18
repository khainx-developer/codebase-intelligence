using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Documents;

namespace CodebaseIntelligence.Connectors.Documents;

internal static partial class MarkdownSectionSplitter
{
    private readonly record struct Heading(int Index, int Level, string Title);

    public static IReadOnlyList<SectionSnapshot> Split(string normalizedText)
    {
        var lines = ReadLines(normalizedText);
        var headings = FindHeadings(lines);

        var sections = new List<SectionSnapshot>();
        // Level 0 is the root section, so it parents top-level headings.
        var stack = new Stack<(int Level, int Ordinal)>();

        var firstHeading = headings.Count > 0 ? headings[0].Index : lines.Count;
        if (HasContent(lines, 0, firstHeading))
        {
            Add(0, "", 1, 0, firstHeading);
        }

        for (var h = 0; h < headings.Count; h++)
        {
            var end = h + 1 < headings.Count ? headings[h + 1].Index : lines.Count;
            Add(headings[h].Level, headings[h].Title, headings[h].Index + 1, headings[h].Index + 1, end);
        }

        return sections;

        // bodyStart and end are 0-based, end exclusive; end is therefore also the 1-based last line.
        void Add(int level, string title, int startLine, int bodyStart, int end)
        {
            while (stack.Count > 0 && stack.Peek().Level >= level)
            {
                stack.Pop();
            }

            var ordinal = sections.Count;
            int? parent = stack.Count > 0 ? stack.Peek().Ordinal : null;
            stack.Push((level, ordinal));
            sections.Add(new SectionSnapshot(ordinal, parent, level, title, BodyText(lines, bodyStart, end), startLine, end));
        }
    }

    private static List<string> ReadLines(string text)
    {
        var lines = new List<string>(text.Split('\n'));
        if (lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static List<Heading> FindHeadings(List<string> lines)
    {
        var headings = new List<Heading>();
        var fenceChar = '\0';
        var fenceLength = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            if (fenceLength > 0)
            {
                if (IsClosingFence(line, fenceChar, fenceLength))
                {
                    fenceLength = 0;
                }

                continue;
            }

            if (TryReadFence(line, out var openChar, out var openLength, out _))
            {
                fenceChar = openChar;
                fenceLength = openLength;
                continue;
            }

            var match = HeadingPattern().Match(line);
            if (match.Success)
            {
                headings.Add(new Heading(i, match.Groups["hashes"].Length, ReadTitle(match.Groups["title"].Value)));
            }
        }

        return headings;
    }

    private static string ReadTitle(string raw)
    {
        var title = raw.Trim();
        return ClosingHashes().Replace(title, "").Trim();
    }

    private static bool IsClosingFence(string line, char fenceChar, int fenceLength) =>
        TryReadFence(line, out var ch, out var length, out var rest)
        && ch == fenceChar
        && length >= fenceLength
        && string.IsNullOrWhiteSpace(rest);

    private static bool TryReadFence(string line, out char fenceChar, out int length, out string rest)
    {
        fenceChar = '\0';
        length = 0;
        rest = "";

        var indent = 0;
        while (indent < line.Length && indent < 3 && line[indent] == ' ')
        {
            indent++;
        }

        if (indent >= line.Length || (line[indent] != '`' && line[indent] != '~'))
        {
            return false;
        }

        var ch = line[indent];
        var end = indent;
        while (end < line.Length && line[end] == ch)
        {
            end++;
        }

        if (end - indent < 3)
        {
            return false;
        }

        fenceChar = ch;
        length = end - indent;
        rest = line[end..];
        return true;
    }

    private static bool HasContent(List<string> lines, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (!string.IsNullOrWhiteSpace(lines[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static string BodyText(List<string> lines, int start, int end)
    {
        while (start < end && string.IsNullOrWhiteSpace(lines[start]))
        {
            start++;
        }

        while (end > start && string.IsNullOrWhiteSpace(lines[end - 1]))
        {
            end--;
        }

        return string.Join('\n', lines.GetRange(start, end - start));
    }

    [GeneratedRegex(@"^ {0,3}(?<hashes>#{1,6})(?:[ \t]+|$)(?<title>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    // The closing run only counts when it is the whole title or is separated from the text by whitespace, so "C#" keeps its hash.
    [GeneratedRegex(@"(?:^|[ \t]+)#+$", RegexOptions.CultureInvariant)]
    private static partial Regex ClosingHashes();
}
