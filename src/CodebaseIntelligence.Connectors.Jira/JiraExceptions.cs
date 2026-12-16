namespace CodebaseIntelligence.Connectors.Jira;

/// <summary>Jira rejected the credentials (401/403). Never retried. The message carries no credential.</summary>
public sealed class JiraAuthException(int statusCode)
    : Exception($"Jira rejected the credentials with HTTP {statusCode}. Check Jira:Email, the API token and the account's project permissions.")
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>A Jira request failed. The message carries the status code only, never the response body.</summary>
public sealed class JiraApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
