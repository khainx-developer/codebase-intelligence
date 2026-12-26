using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.GitHub;

public interface IPullRequestStore
{
    Task<DateTimeOffset?> GetCursorAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    /// <summary>
    /// One transaction: upsert the pull requests by number, replace their commit links, and write the cursor.
    /// The cursor never moves backward; a null or not-later <paramref name="newCursor"/> leaves it as stored.
    /// Nothing is stored when it fails.
    /// </summary>
    Task SaveRunAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<PullRequestSnapshot> pullRequests,
        DateTimeOffset? newCursor,
        DateTimeOffset completedAt,
        CancellationToken ct);
}
