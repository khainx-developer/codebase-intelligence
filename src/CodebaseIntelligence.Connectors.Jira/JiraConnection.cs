namespace CodebaseIntelligence.Connectors.Jira;

/// <summary>Credentials for one Jira site and account. The token is never printed: <see cref="ToString"/> redacts it.</summary>
public sealed record JiraConnection(string SiteUrl, string Email, string ApiToken)
{
    public override string ToString() => $"JiraConnection {{ SiteUrl = {SiteUrl}, Email = {Email}, ApiToken = <redacted> }}";
}
