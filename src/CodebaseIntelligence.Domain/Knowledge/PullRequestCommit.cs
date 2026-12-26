using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>Links a pull request to a commit by SHA. <see cref="GitCommitId"/> is set only when change detection has stored that commit.</summary>
public sealed class PullRequestCommit
{
    public required PullRequestId PullRequestId { get; init; }
    public required string Sha { get; init; }
    public GitCommitId? GitCommitId { get; set; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
}
