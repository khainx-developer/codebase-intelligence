using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Git;

public interface IGitChangeStore
{
    Task<string?> GetCheckpointAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    /// <summary>
    /// One transaction: upsert the commits and their file changes, then compare-and-set the checkpoint on
    /// <paramref name="expectedPreviousSha"/>. Returns false, storing nothing, when another writer moved the checkpoint first.
    /// </summary>
    Task<bool> SaveRangeAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? expectedPreviousSha,
        IReadOnlyList<GitCommitInfo> commits,
        string newCheckpointSha,
        DateTimeOffset completedAt,
        CancellationToken ct);

    /// <summary>Writes the checkpoint only, with no commits: the first-run baseline and the force-push re-baseline. Same compare-and-set.</summary>
    Task<bool> SetBaselineAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? expectedPreviousSha,
        string sha,
        DateTimeOffset at,
        CancellationToken ct);
}
