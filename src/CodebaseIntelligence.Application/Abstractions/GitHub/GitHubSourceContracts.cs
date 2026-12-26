using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.GitHub;

/// <param name="ApiToken">Required on create. On update, null keeps the stored token.</param>
public sealed record GitHubSourceInput(
    RepositoryId RepositoryId,
    string Owner,
    string Name,
    bool Enabled,
    string? ApiToken);

/// <summary>What the API shows. It says whether a token is set, never what it is.</summary>
public sealed record GitHubSourceDto(
    GitHubSourceId Id,
    WorkspaceId WorkspaceId,
    RepositoryId RepositoryId,
    string Owner,
    string Name,
    bool Enabled,
    bool TokenSet,
    DateTimeOffset UpdatedAt);

public interface IGitHubSourceService
{
    Task<ServiceResult<IReadOnlyList<GitHubSourceDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct);

    Task<ServiceResult<GitHubSourceDto>> CreateAsync(WorkspaceId workspace, GitHubSourceInput input, CancellationToken ct);

    Task<ServiceResult<GitHubSourceDto>> UpdateAsync(WorkspaceId workspace, GitHubSourceId id, GitHubSourceInput input, CancellationToken ct);

    Task<ServiceResult<GitHubSourceDto>> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct);
}
