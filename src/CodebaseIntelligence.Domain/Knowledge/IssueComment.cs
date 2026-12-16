using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class IssueComment
{
    public required IssueCommentId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required IssueId IssueId { get; init; }
    public required string JiraCommentId { get; init; }
    public required string Author { get; set; }
    public required DateTimeOffset CreatedAt { get; set; }

    /// <summary>Plain text converted from the Atlassian Document Format body.</summary>
    public required string Body { get; set; }
}
