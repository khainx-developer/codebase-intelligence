using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Abstractions.Audit;

public static partial class AuditArgumentRedactor
{
    public const int MaxLength = 2048;
    public const string TruncationMarker = "...[truncated]";

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "query",
        "limit",
        "cursor",
        "repositoryId",
        "kind",
        "language",
        "symbolId",
        "depth",
        "question",
        "tokenBudget",
        "includeProposed",
        "issueKey",
        "projectKey",
        "status",
        "includeComments",
        "documentId",
        "sectionId",
        "headingPath",
    };

    public static IReadOnlySet<string> AllowedArguments => Allowed;

    // Mirrors ApiKeyGenerator's key format; update both together if the format changes.
    [GeneratedRegex(@"ci_[a-z0-9]{8}_[A-Za-z0-9_-]{43}", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPattern();

    public static string Redact(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.Count == 0)
        {
            return "{}";
        }

        var filtered = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in arguments)
        {
            if (Allowed.Contains(key))
            {
                filtered[key] = value;
            }
        }

        var json = JsonSerializer.Serialize(filtered);
        json = ApiKeyPattern().Replace(json, "[REDACTED]");

        if (json.Length <= MaxLength)
        {
            return json;
        }

        var keep = MaxLength - TruncationMarker.Length;
        return json[..keep] + TruncationMarker;
    }
}
