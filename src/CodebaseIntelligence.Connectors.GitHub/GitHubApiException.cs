namespace CodebaseIntelligence.Connectors.GitHub;

/// <summary>A GitHub request failed. The message carries the status code only, never the response body or a credential.</summary>
public sealed class GitHubApiException(int statusCode) : Exception($"GitHub returned {statusCode}")
{
    public int StatusCode { get; } = statusCode;
}
