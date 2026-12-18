using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Linking;

/// <summary>
/// Finds repository-relative file path mentions line by line. A candidate has at least one "/" and ends in a file
/// extension. "\" becomes "/", a leading "./" or "/" is dropped, and "#fragment" and ":line" suffixes are not part
/// of the token. URLs are ignored. Paths with ".." segments are never returned.
/// </summary>
public static partial class MarkdownPathExtractor
{
    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9+.\-]*://\S*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Url();

    [GeneratedRegex(@"[A-Za-z0-9_.\-/\\]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Token();

    [GeneratedRegex(@"^[^/]+\.[A-Za-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FileName();

    /// <summary>Every occurrence with its normalized path and 1-based line, in text order.</summary>
    public static IReadOnlyList<(string Path, int Line)> Extract(string text)
    {
        var found = new List<(string Path, int Line)>();
        var line = 0;
        foreach (var current in text.Split('\n'))
        {
            line++;
            var withoutUrls = Url().Replace(current, " ");
            foreach (Match match in Token().Matches(withoutUrls))
            {
                if (TryNormalize(match.Value, out var path))
                {
                    found.Add((path, line));
                }
            }
        }

        return found;
    }

    private static bool TryNormalize(string token, out string path)
    {
        path = token.Replace('\\', '/').TrimEnd('.', '-');
        if (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        path = path.TrimStart('/');
        if (!path.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        var segments = path.Split('/');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            return false;
        }

        return FileName().IsMatch(segments[^1]);
    }
}
