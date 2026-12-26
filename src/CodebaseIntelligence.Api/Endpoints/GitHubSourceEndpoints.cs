using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Api.Endpoints;

/// <summary>
/// GitHub sources for a workspace (ADR 0037). Admin only: the personal access token is accepted on create and update,
/// and is never returned. Responses say only whether a token is set.
/// </summary>
public static class GitHubSourceEndpoints
{
    public static IEndpointRouteBuilder MapGitHubSourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/workspaces/{workspaceId:guid}/github-sources")
            .RequireAuthorization(Auth.ApiKeyAuth.AdminPolicy);

        group.MapGet("", ListSources);
        group.MapPost("", CreateSource);
        group.MapPut("/{sourceId:guid}", UpdateSource);
        group.MapDelete("/{sourceId:guid}", DeleteSource);

        return app;
    }

    private static async Task<IResult> ListSources(Guid workspaceId, IGitHubSourceService sources, CancellationToken ct)
    {
        var result = await sources.ListAsync(new WorkspaceId(workspaceId), ct);
        return result.Outcome == ServiceOutcome.Ok ? Results.Ok(result.Value) : Results.StatusCode(500);
    }

    private static async Task<IResult> CreateSource(
        Guid workspaceId,
        GitHubSourceRequest body,
        IGitHubSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.CreateAsync(new WorkspaceId(workspaceId), body.ToInput(), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created($"/workspaces/{workspaceId}/github-sources/{result.Value!.Id.Value}", result.Value),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            ServiceOutcome.NotFound => Results.NotFound(new { error = result.Error }),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> UpdateSource(
        Guid workspaceId,
        Guid sourceId,
        GitHubSourceRequest body,
        IGitHubSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.UpdateAsync(new WorkspaceId(workspaceId), new GitHubSourceId(sourceId), body.ToInput(), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> DeleteSource(
        Guid workspaceId,
        Guid sourceId,
        IGitHubSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.DeleteAsync(new WorkspaceId(workspaceId), new GitHubSourceId(sourceId), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            _ => Results.StatusCode(500),
        };
    }

    /// <param name="ApiToken">Required on create. Omit or leave empty on update to keep the stored token.</param>
    public sealed record GitHubSourceRequest(
        Guid RepositoryId,
        string Owner,
        string Name,
        bool? Enabled,
        string? ApiToken)
    {
        public GitHubSourceInput ToInput() => new(
            new RepositoryId(RepositoryId),
            Owner ?? string.Empty,
            Name ?? string.Empty,
            Enabled ?? true,
            ApiToken);
    }
}
