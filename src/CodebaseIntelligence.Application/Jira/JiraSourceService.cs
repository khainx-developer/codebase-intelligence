using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Jira;

public sealed class JiraSourceService(IJiraSourceStore sources, ISecretStore secrets, TimeProvider time) : IJiraSourceService
{
    public async Task<ServiceResult<IReadOnlyList<JiraSourceDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct)
    {
        var rows = await sources.ListAsync(workspace, ct);
        var result = new List<JiraSourceDto>(rows.Count);
        foreach (var row in rows)
        {
            result.Add(await ToDtoAsync(row, ct));
        }

        return new ServiceResult<IReadOnlyList<JiraSourceDto>>(ServiceOutcome.Ok, result, null);
    }

    public async Task<ServiceResult<JiraSourceDto>> CreateAsync(WorkspaceId workspace, JiraSourceInput input, CancellationToken ct)
    {
        var token = NormalizeToken(input.ApiToken);
        var error = JiraSourceValidation.Validate(input.SiteUrl, input.Email, input.ProjectKey, input.AcceptanceCriteriaFieldId, token, tokenRequired: true);
        if (error is not null)
        {
            return Fail<JiraSourceDto>(ServiceOutcome.Invalid, error);
        }

        if (await sources.ProjectKeyExistsAsync(workspace, input.ProjectKey, ct))
        {
            return Fail<JiraSourceDto>(ServiceOutcome.Conflict, $"A Jira source for project {input.ProjectKey} already exists in this workspace.");
        }

        var now = time.GetUtcNow();
        var source = new JiraSource
        {
            Id = JiraSourceId.New(),
            WorkspaceId = workspace,
            SiteUrl = input.SiteUrl,
            Email = input.Email,
            ProjectKey = input.ProjectKey,
            AcceptanceCriteriaFieldId = input.AcceptanceCriteriaFieldId,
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

        return new ServiceResult<JiraSourceDto>(ServiceOutcome.Created, await ToDtoAsync(source, ct), null);
    }

    public async Task<ServiceResult<JiraSourceDto>> UpdateAsync(WorkspaceId workspace, JiraSourceId id, JiraSourceInput input, CancellationToken ct)
    {
        var source = await sources.GetAsync(workspace, id, ct);
        if (source is null)
        {
            return Fail<JiraSourceDto>(ServiceOutcome.NotFound, "Jira source not found.");
        }

        // The project key is fixed; changing it means a new source, so its checkpoint and issues stay clear.
        if (!string.Equals(input.ProjectKey, source.ProjectKey, StringComparison.Ordinal))
        {
            return Fail<JiraSourceDto>(ServiceOutcome.Invalid, "The project key of a Jira source cannot change. Create a new source instead.");
        }

        var token = NormalizeToken(input.ApiToken);
        var error = JiraSourceValidation.Validate(input.SiteUrl, input.Email, input.ProjectKey, input.AcceptanceCriteriaFieldId, token, tokenRequired: false);
        if (error is not null)
        {
            return Fail<JiraSourceDto>(ServiceOutcome.Invalid, error);
        }

        if (token is not null)
        {
            await secrets.SetAsync(source.SecretName, token, ct);
        }

        source.SiteUrl = input.SiteUrl;
        source.Email = input.Email;
        source.AcceptanceCriteriaFieldId = input.AcceptanceCriteriaFieldId;
        source.Enabled = input.Enabled;
        source.UpdatedAt = time.GetUtcNow();
        await sources.UpdateAsync(source, ct);

        return new ServiceResult<JiraSourceDto>(ServiceOutcome.Ok, await ToDtoAsync(source, ct), null);
    }

    public async Task<ServiceResult<JiraSourceDto>> DeleteAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct)
    {
        var source = await sources.GetAsync(workspace, id, ct);
        if (source is null)
        {
            return Fail<JiraSourceDto>(ServiceOutcome.NotFound, "Jira source not found.");
        }

        // The row goes first: a leftover secret with no row is harmless, while a row with no secret would sync with nothing.
        await sources.DeleteAsync(workspace, id, ct);
        await secrets.DeleteAsync(source.SecretName, ct);
        return new ServiceResult<JiraSourceDto>(ServiceOutcome.Ok, await ToDtoAsync(source, ct), null);
    }

    private async Task<JiraSourceDto> ToDtoAsync(JiraSource source, CancellationToken ct) =>
        new(
            source.Id,
            source.WorkspaceId,
            source.SiteUrl,
            source.Email,
            source.ProjectKey,
            source.AcceptanceCriteriaFieldId,
            source.Enabled,
            await secrets.ExistsAsync(source.SecretName, ct),
            source.UpdatedAt);

    private static string? NormalizeToken(string? token) => string.IsNullOrEmpty(token) ? null : token;

    private static ServiceResult<T> Fail<T>(ServiceOutcome outcome, string error) => new(outcome, default, error);
}
