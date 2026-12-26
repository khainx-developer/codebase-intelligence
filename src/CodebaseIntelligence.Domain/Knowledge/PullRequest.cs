using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>A GitHub pull request as last fetched. Read-only mirror; the platform never writes back to GitHub.</summary>
public sealed class PullRequest
{
    public required PullRequestId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required int Number { get; init; }
    public required string Title { get; set; }

    /// <summary>Truncated to at most 8000 characters.</summary>
    public required string Body { get; set; }
    public required string State { get; set; }
    public required string Author { get; set; }
    public required string BaseRef { get; set; }
    public required string HeadRef { get; set; }
    public required string HeadSha { get; set; }
    public DateTimeOffset? MergedAt { get; set; }
    public required DateTimeOffset CreatedAtSource { get; init; }
    public required DateTimeOffset UpdatedAtSource { get; set; }
    public required string HtmlUrl { get; set; }
    public Origin Origin { get; set; } = Origin.SourceSystem;

    /// <summary>The display reference, e.g. <c>#123</c>.</summary>
    public required string Reference { get; init; }
}
