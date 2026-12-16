using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>A Jira issue as last fetched. Its relationships (epic, parent, links) live in the relationship table.</summary>
public sealed class Issue
{
    public required IssueId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }

    /// <summary>The Jira issue key, e.g. <c>PAY-123</c>.</summary>
    public required string Key { get; init; }
    public required string ProjectKey { get; set; }
    public required string IssueType { get; set; }
    public required string Status { get; set; }
    public required string Summary { get; set; }

    /// <summary>Plain text converted from the Atlassian Document Format body.</summary>
    public required string Description { get; set; }
    public required string SourceUrl { get; set; }

    /// <summary>The Jira <c>updated</c> timestamp of the payload this row was built from.</summary>
    public required DateTimeOffset FetchedVersion { get; set; }
    public Origin Origin { get; set; } = Origin.SourceSystem;
}
