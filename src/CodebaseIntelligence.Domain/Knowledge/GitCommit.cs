using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>A commit seen by change detection. Created only for commits at or after the baseline; there is no history backfill (ADR 0036).</summary>
public sealed class GitCommit
{
    public required GitCommitId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required string Sha { get; init; }
    public required IReadOnlyList<string> ParentShas { get; init; }
    public required string AuthorName { get; init; }
    public required string AuthorEmail { get; init; }
    public required DateTimeOffset AuthoredAt { get; init; }
    public required DateTimeOffset CommittedAt { get; init; }

    /// <summary>First line of the message, truncated.</summary>
    public required string Subject { get; init; }
}
