using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Linking;

/// <summary>
/// Finds type-like names (PascalCase, at least five characters) in prose, line by line. Short or lower-case words are
/// skipped because they match too many unrelated symbols to be a useful signal.
/// </summary>
public static partial class SymbolNameExtractor
{
    [GeneratedRegex(@"(?<![A-Za-z0-9_])[A-Z][A-Za-z0-9_]{4,}(?![A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamePattern();

    /// <summary>Every occurrence with its 1-based line, in text order.</summary>
    public static IReadOnlyList<(string Name, int Line)> Extract(string text)
    {
        var found = new List<(string Name, int Line)>();
        var line = 0;
        foreach (var current in text.Split('\n'))
        {
            line++;
            foreach (Match match in NamePattern().Matches(current))
            {
                found.Add((match.Value, line));
            }
        }

        return found;
    }
}
