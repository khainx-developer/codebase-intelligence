using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.Jira;

/// <summary>Checks a Jira source before anything is stored. Returns the first problem, or null when valid.</summary>
public static partial class JiraSourceValidation
{
    private const int MaxTokenLength = 512;

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectKeyPattern();

    [GeneratedRegex(@"^customfield_\d{1,10}$", RegexOptions.CultureInvariant)]
    private static partial Regex CustomFieldPattern();

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    public static string? Validate(string siteUrl, string email, string projectKey, string acceptanceCriteriaFieldId, string? apiToken, bool tokenRequired)
    {
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(site.Host))
        {
            return "Site URL must be an absolute https URL, for example https://example.atlassian.net.";
        }

        if (email.Length > 254 || !EmailPattern().IsMatch(email))
        {
            return "Email must be the Atlassian account email.";
        }

        if (!ProjectKeyPattern().IsMatch(projectKey))
        {
            return "Project key must be uppercase letters and digits, starting with a letter, for example PAY.";
        }

        if (acceptanceCriteriaFieldId.Length > 0 && !CustomFieldPattern().IsMatch(acceptanceCriteriaFieldId))
        {
            return "Acceptance criteria field must be empty or a custom field id such as customfield_10042.";
        }

        if (tokenRequired && string.IsNullOrEmpty(apiToken))
        {
            return "An API token is required for a new Jira source.";
        }

        if (apiToken is not null && (apiToken.Length == 0 || apiToken.Length > MaxTokenLength || apiToken.Any(char.IsWhiteSpace)))
        {
            return "API token must be non-empty, at most 512 characters, and contain no spaces.";
        }

        return null;
    }
}
