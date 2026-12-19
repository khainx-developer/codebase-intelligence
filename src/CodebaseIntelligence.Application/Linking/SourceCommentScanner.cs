using System.Text;

namespace CodebaseIntelligence.Application.Linking;

/// <summary>
/// Finds the comment text of C-style source (C#, TypeScript, JavaScript) in an ingested chunk. It is a lexical scan:
/// string and template literals are skipped so a "//" inside a string is not taken for a comment. Each physical line
/// of a comment becomes one segment with its own 1-based line number, so a key is reported on the line it is on.
/// Known limits: JavaScript regex literals are not recognised, so a "//" inside one reads as a comment; and a chunk
/// that starts inside a block comment or string reads its comment text as code, so a key there can be missed.
/// </summary>
public static class SourceCommentScanner
{
    private static readonly HashSet<string> SupportedLanguages = new(StringComparer.Ordinal) { "CSharp", "TypeScript", "JavaScript" };

    public readonly record struct CommentLine(int Line, string Text);

    public static IReadOnlyList<CommentLine> Scan(string language, string text, int startLine)
    {
        if (!SupportedLanguages.Contains(language))
        {
            return [];
        }

        var result = new List<CommentLine>();
        var buffer = new StringBuilder();
        var line = startLine;
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (c == '/' && Next(text, i) == '/')
            {
                var segmentLine = line;
                i += 2;
                while (i < text.Length && text[i] != '\n')
                {
                    buffer.Append(text[i]);
                    i++;
                }

                Flush(result, segmentLine, buffer);
            }
            else if (c == '/' && Next(text, i) == '*')
            {
                i += 2;
                while (i < text.Length && !(text[i] == '*' && Next(text, i) == '/'))
                {
                    if (text[i] == '\n')
                    {
                        Flush(result, line, buffer);
                        line++;
                    }
                    else
                    {
                        buffer.Append(text[i]);
                    }

                    i++;
                }

                Flush(result, line, buffer);
                i = Math.Min(i + 2, text.Length);
            }
            else if (c is '"' or '\'' or '`')
            {
                // C# verbatim strings (@"...") do not treat a backslash as an escape.
                var verbatim = c == '"' && i > 0 && text[i - 1] == '@';
                i = SkipLiteral(text, i, verbatim, ref line);
            }
            else
            {
                i++;
            }
        }

        return result;
    }

    private static char? Next(string text, int i) => i + 1 < text.Length ? text[i + 1] : null;

    // An unterminated ordinary string ends at its line, so one stray quote cannot hide the rest of the file.
    private static int SkipLiteral(string text, int start, bool verbatim, ref int line)
    {
        var quote = text[start];
        var i = start + 1;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                if (quote != '`')
                {
                    return i;
                }

                line++;
                i++;
                continue;
            }

            if (c == '\\' && !verbatim)
            {
                i += 2;
                continue;
            }

            if (c == quote)
            {
                if (verbatim && Next(text, i) == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return i;
    }

    private static void Flush(List<CommentLine> result, int line, StringBuilder buffer)
    {
        var text = buffer.ToString().Trim();
        buffer.Clear();
        if (text.Length > 0)
        {
            result.Add(new CommentLine(line, text));
        }
    }
}
