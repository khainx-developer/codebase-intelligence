using System.Text;
using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Abstractions.Query;

public sealed class SearchQuery
{
    public const int MaxTokens = 16;
    private static readonly Regex TokenRegex = new(@"[a-z0-9]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private SearchQuery(IReadOnlyList<string> tokens) => Tokens = tokens;

    public IReadOnlyList<string> Tokens { get; }

    public static bool TryParse(string? text, out SearchQuery? query, out string? error)
    {
        query = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        var normalized = TokenizeForSearch(text);
        if (normalized.Length == 0)
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        var matches = TokenRegex.Matches(normalized);
        if (matches.Count == 0)
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        if (matches.Count > MaxTokens)
        {
            error = $"Search query exceeds the maximum of {MaxTokens} tokens.";
            return false;
        }

        var tokens = new string[matches.Count];
        for (var i = 0; i < matches.Count; i++)
        {
            tokens[i] = matches[i].Value;
        }

        query = new SearchQuery(tokens);
        return true;
    }

    public string ToTsQuery() => ToTsQuery(and: true);

    public string ToOrTsQuery() => ToTsQuery(and: false);

    public string Fingerprint() => string.Join('\u001f', Tokens);

    public static bool TryParseOr(string? text, out SearchQuery? query, out string? error)
    {
        query = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        var normalized = TokenizeForSearch(text);
        if (normalized.Length == 0)
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        var matches = TokenRegex.Matches(normalized);
        if (matches.Count == 0)
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        var tokens = new List<string>(matches.Count);
        for (var i = 0; i < matches.Count; i++)
        {
            var t = matches[i].Value;
            if (StopWords.Contains(t))
            {
                continue;
            }

            tokens.Add(t);
        }

        if (tokens.Count == 0)
        {
            error = "Search query must contain at least one token.";
            return false;
        }

        if (tokens.Count > MaxTokens)
        {
            error = $"Search query exceeds the maximum of {MaxTokens} tokens.";
            return false;
        }

        query = new SearchQuery(tokens);
        return true;
    }

    private string ToTsQuery(bool and)
    {
        if (Tokens.Count == 0)
        {
            return string.Empty;
        }

        var sep = and ? " & " : " | ";
        var sb = new StringBuilder();
        for (var i = 0; i < Tokens.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(sep);
            }

            sb.Append(Tokens[i]);
            if (and && i == Tokens.Count - 1)
            {
                sb.Append(":*");
            }
        }

        return sb.ToString();
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "are", "as", "at", "be", "by", "for", "from", "how", "in", "is", "it",
        "of", "on", "or", "that", "the", "this", "to", "was", "where", "which", "with",
    };

    internal static string TokenizeForSearch(string text)
    {
        var punct = Regex.Replace(text, @"[^A-Za-z0-9]+", " ");
        var camel = Regex.Replace(punct, @"([a-z0-9])([A-Z])", "$1 $2", RegexOptions.CultureInvariant);
        var lower = camel.ToLowerInvariant();
        return Regex.Replace(lower, @"[^a-z0-9]+", " ");
    }
}
