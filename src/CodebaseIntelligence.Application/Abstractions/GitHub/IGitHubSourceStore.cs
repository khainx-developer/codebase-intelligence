using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.GitHub;

public interface IGitHubSourceStore
{
    Task<IReadOnlyList<GitHubSource>> ListAsync(WorkspaceId workspace, CancellationToken ct);

    /// <summary>Enabled sources of every workspace, for the sync worker.</summary>
    Task<IReadOnlyList<GitHubSource>> ListEnabledAsync(CancellationToken ct);

    Task<GitHubSource?> GetAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct);

    Task<bool> RepositoryHasSourceAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    /// <summary>True when the repository exists in the workspace.</summary>
    Task<bool> RepositoryExistsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    Task AddAsync(GitHubSource source, CancellationToken ct);

    /// <summary>Saves the changed fields of a source returned by <see cref="GetAsync"/>.</summary>
    Task UpdateAsync(GitHubSource source, CancellationToken ct);

    Task<bool> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct);
}
