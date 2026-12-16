using System.Globalization;

namespace CodebaseIntelligence.Application.Abstractions.Jira;

/// <summary>
/// <c>SourceEvidence</c> has no path or external-key field, so Jira evidence is carried in its 64-character
/// <c>CommitSha</c> column as <c>jira:&lt;KEY&gt;@&lt;updated&gt;</c>.
/// </summary>
public static class JiraEvidence
{
    private const int CommitShaColumnLength = 64;
    private const string UpdatedFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    // "jira:" + "@" + a 20-character timestamp.
    public const int MaxKeyLength = CommitShaColumnLength - 5 - 1 - 20;

    public static string Marker(string jiraKey, DateTimeOffset updated) =>
        string.Create(CultureInfo.InvariantCulture, $"jira:{jiraKey}@{updated.UtcDateTime.ToString(UpdatedFormat, CultureInfo.InvariantCulture)}");
}
