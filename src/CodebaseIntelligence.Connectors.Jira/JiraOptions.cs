namespace CodebaseIntelligence.Connectors.Jira;

public sealed class JiraOptions
{
    public const string SectionName = "Jira";

    public bool Enabled { get; set; }

    /// <summary>Jira Cloud site, e.g. <c>https://example.atlassian.net</c>.</summary>
    public string SiteUrl { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>Supplied through an environment variable (<c>Jira__ApiToken</c>) or user secrets, never appsettings or the database.</summary>
    public string ApiToken { get; set; } = string.Empty;

    public List<string> ProjectKeys { get; set; } = [];

    /// <summary>Custom field id of "Acceptance Criteria"; it differs per Jira site, e.g. <c>customfield_10042</c>.</summary>
    public string AcceptanceCriteriaFieldId { get; set; } = string.Empty;

    /// <summary>Workspace that owns the fetched issues.</summary>
    public string WorkspaceId { get; set; } = string.Empty;
}
