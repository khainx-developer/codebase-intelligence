using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>Per-repository pull-request paging cursor. Advanced only in the transaction that stores the fetched pull requests.</summary>
public sealed class GitHubSyncCheckpoint
{
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    // Invariant: every pull request with updated_at <= this value is stored. Pages are read oldest-first, so a capped run
    // stops with the cursor at the last pull request it stored and everything unfetched is newer. Null = never synced.
    public DateTimeOffset? UpdatedAtCursor { get; set; }

    public required DateTimeOffset CompletedAt { get; set; }
}
