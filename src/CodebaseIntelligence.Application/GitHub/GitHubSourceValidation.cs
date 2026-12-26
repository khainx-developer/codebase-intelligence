using System.Text.RegularExpressions;

namespace CodebaseIntelligence.Application.GitHub;

/// <summary>Checks a GitHub source before anything is stored. Returns the first problem, or null when valid.</summary>
public static partial class GitHubSourceValidation
{
    private const int MaxTokenLength = 512;

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnerPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public static string? Validate(string owner, string name, string? apiToken, bool tokenRequired)
    {
        if (!OwnerPattern().IsMatch(owner))
        {
            return "Owner must be a GitHub user or organization name, for example my-org.";
        }

        if (!NamePattern().IsMatch(name) || name is "." or "..")
        {
            return "Name must be a GitHub repository name, for example my-repo.";
        }

        if (tokenRequired && string.IsNullOrEmpty(apiToken))
        {
            return "A personal access token is required for a new GitHub source.";
        }

        if (apiToken is not null && (apiToken.Length == 0 || apiToken.Length > MaxTokenLength || apiToken.Any(char.IsWhiteSpace)))
        {
            return "Token must be non-empty, at most 512 characters, and contain no spaces.";
        }

        return null;
    }
}
