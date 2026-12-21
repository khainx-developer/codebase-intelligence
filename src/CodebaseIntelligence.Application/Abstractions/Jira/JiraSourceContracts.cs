using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Jira;

public interface IJiraSourceStore
{
    Task<IReadOnlyList<JiraSource>> ListAsync(WorkspaceId workspace, CancellationToken ct);

    /// <summary>Enabled sources of every workspace, for the sync worker.</summary>
    Task<IReadOnlyList<JiraSource>> ListEnabledAsync(CancellationToken ct);

    Task<JiraSource?> GetAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct);

    Task<bool> ProjectKeyExistsAsync(WorkspaceId workspace, string projectKey, CancellationToken ct);

    Task AddAsync(JiraSource source, CancellationToken ct);

    /// <summary>Saves the changed fields of a source returned by <see cref="GetAsync"/>.</summary>
    Task UpdateAsync(JiraSource source, CancellationToken ct);

    Task<bool> DeleteAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct);
}

/// <param name="ApiToken">Required on create. On update, null keeps the stored token.</param>
public sealed record JiraSourceInput(
    string SiteUrl,
    string Email,
    string ProjectKey,
    string AcceptanceCriteriaFieldId,
    bool Enabled,
    string? ApiToken);

/// <summary>What the API shows. It says whether a token is set, never what it is.</summary>
public sealed record JiraSourceDto(
    JiraSourceId Id,
    WorkspaceId WorkspaceId,
    string SiteUrl,
    string Email,
    string ProjectKey,
    string AcceptanceCriteriaFieldId,
    bool Enabled,
    bool TokenSet,
    DateTimeOffset UpdatedAt);

public interface IJiraSourceService
{
    Task<ServiceResult<IReadOnlyList<JiraSourceDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct);

    Task<ServiceResult<JiraSourceDto>> CreateAsync(WorkspaceId workspace, JiraSourceInput input, CancellationToken ct);

    Task<ServiceResult<JiraSourceDto>> UpdateAsync(WorkspaceId workspace, JiraSourceId id, JiraSourceInput input, CancellationToken ct);

    Task<ServiceResult<JiraSourceDto>> DeleteAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct);
}
