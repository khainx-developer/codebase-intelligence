using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Linking;

/// <summary>Finds Jira-style keys line by line. Case-sensitive: "pay-123" is not a key.</summary>
public static partial class JiraKeyExtractor
{
    // The lookarounds keep a key from starting or ending inside a longer token such as "x_PAY-1" or "PAY-1a".
    // A trailing "-" is allowed so branch names like "PAY-456-refund" match.
    [GeneratedRegex(@"(?<![A-Za-z0-9_-])[A-Z][A-Z0-9]+-\d+(?![A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyPattern();

    /// <summary>Every occurrence with its 1-based line, in text order.</summary>
    public static IReadOnlyList<(string Key, int Line)> Extract(string text)
    {
        var found = new List<(string Key, int Line)>();
        var line = 0;
        foreach (var current in text.Split('\n'))
        {
            line++;
            foreach (Match match in KeyPattern().Matches(current))
            {
                found.Add((match.Value, line));
            }
        }

        return found;
    }

    /// <summary>The project prefix of a key, such as "PAY" for "PAY-123".</summary>
    public static string ProjectOf(string key) => key[..key.LastIndexOf('-')];
}
