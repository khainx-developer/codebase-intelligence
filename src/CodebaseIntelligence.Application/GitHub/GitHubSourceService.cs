using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.GitHub;

public sealed class GitHubSourceService(IGitHubSourceStore sources, ISecretStore secrets, TimeProvider time) : IGitHubSourceService
{
    public async Task<ServiceResult<IReadOnlyList<GitHubSourceDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct)
    {
        var rows = await sources.ListAsync(workspace, ct);
        var result = new List<GitHubSourceDto>(rows.Count);
        foreach (var row in rows)
        {
            result.Add(await ToDtoAsync(row, ct));
        }

        return new ServiceResult<IReadOnlyList<GitHubSourceDto>>(ServiceOutcome.Ok, result, null);
    }

    public async Task<ServiceResult<GitHubSourceDto>> CreateAsync(WorkspaceId workspace, GitHubSourceInput input, CancellationToken ct)
    {
        var token = NormalizeToken(input.ApiToken);
        var error = GitHubSourceValidation.Validate(input.Owner, input.Name, token, tokenRequired: true);
        if (error is not null)
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.Invalid, error);
        }

        if (!await sources.RepositoryExistsAsync(workspace, input.RepositoryId, ct))
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.NotFound, "Repository not found.");
        }

        if (await sources.RepositoryHasSourceAsync(workspace, input.RepositoryId, ct))
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.Conflict, "A GitHub source for this repository already exists.");
        }

        var now = time.GetUtcNow();
        var source = new GitHubSource
        {
            Id = GitHubSourceId.New(),
            WorkspaceId = workspace,
            RepositoryId = input.RepositoryId,
            Owner = input.Owner,
            Name = input.Name,
            Enabled = input.Enabled,
            CreatedAt = now,
            UpdatedAt = now,
        };

        // The secret is written first, so a stored source never exists without its token. If the row fails to save, the secret is removed.
        await secrets.SetAsync(source.SecretName, token!, ct);
        try
        {
            await sources.AddAsync(source, ct);
        }
        catch
        {
            await secrets.DeleteAsync(source.SecretName, CancellationToken.None);
            throw;
        }

        return new ServiceResult<GitHubSourceDto>(ServiceOutcome.Created, await ToDtoAsync(source, ct), null);
    }

    public async Task<ServiceResult<GitHubSourceDto>> UpdateAsync(WorkspaceId workspace, GitHubSourceId id, GitHubSourceInput input, CancellationToken ct)
    {
        var source = await sources.GetAsync(workspace, id, ct);
        if (source is null)
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.NotFound, "GitHub source not found.");
        }

        // The repository is fixed; changing it means a new source, so its checkpoint and pull requests stay clear.
        if (input.RepositoryId != source.RepositoryId)
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.Invalid, "The repository of a GitHub source cannot change. Create a new source instead.");
        }

        var token = NormalizeToken(input.ApiToken);
        var error = GitHubSourceValidation.Validate(input.Owner, input.Name, token, tokenRequired: false);
        if (error is not null)
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.Invalid, error);
        }

        if (token is not null)
        {
            await secrets.SetAsync(source.SecretName, token, ct);
        }

        source.Owner = input.Owner;
        source.Name = input.Name;
        source.Enabled = input.Enabled;
        source.UpdatedAt = time.GetUtcNow();
        await sources.UpdateAsync(source, ct);

        return new ServiceResult<GitHubSourceDto>(ServiceOutcome.Ok, await ToDtoAsync(source, ct), null);
    }

    public async Task<ServiceResult<GitHubSourceDto>> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct)
    {
        var source = await sources.GetAsync(workspace, id, ct);
        if (source is null)
        {
            return Fail<GitHubSourceDto>(ServiceOutcome.NotFound, "GitHub source not found.");
        }

        // The row goes first: a leftover secret with no row is harmless, while a row with no secret would sync with nothing.
        await sources.DeleteAsync(workspace, id, ct);
        await secrets.DeleteAsync(source.SecretName, ct);
        return new ServiceResult<GitHubSourceDto>(ServiceOutcome.Ok, await ToDtoAsync(source, ct), null);
    }

    private async Task<GitHubSourceDto> ToDtoAsync(GitHubSource source, CancellationToken ct) =>
        new(
            source.Id,
            source.WorkspaceId,
            source.RepositoryId,
            source.Owner,
            source.Name,
            source.Enabled,
            await secrets.ExistsAsync(source.SecretName, ct),
            source.UpdatedAt);

    private static string? NormalizeToken(string? token) => string.IsNullOrEmpty(token) ? null : token;

    private static ServiceResult<T> Fail<T>(ServiceOutcome outcome, string error) => new(outcome, default, error);
}
