using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Api.Endpoints;

/// <summary>
/// Jira sources for a workspace (ADR 0035). Admin only: the API token is accepted on create and update, and is never
/// returned. Responses say only whether a token is set.
/// </summary>
public static class JiraSourceEndpoints
{
    public static IEndpointRouteBuilder MapJiraSourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/workspaces/{workspaceId:guid}/jira-sources")
            .RequireAuthorization(Auth.ApiKeyAuth.AdminPolicy);

        group.MapGet("", ListSources);
        group.MapPost("", CreateSource);
        group.MapPut("/{sourceId:guid}", UpdateSource);
        group.MapDelete("/{sourceId:guid}", DeleteSource);

        return app;
    }

    private static async Task<IResult> ListSources(Guid workspaceId, IJiraSourceService sources, CancellationToken ct)
    {
        var result = await sources.ListAsync(new WorkspaceId(workspaceId), ct);
        return result.Outcome == ServiceOutcome.Ok ? Results.Ok(result.Value) : Results.StatusCode(500);
    }

    private static async Task<IResult> CreateSource(
        Guid workspaceId,
        JiraSourceRequest body,
        IJiraSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.CreateAsync(new WorkspaceId(workspaceId), body.ToInput(), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created($"/workspaces/{workspaceId}/jira-sources/{result.Value!.Id.Value}", result.Value),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> UpdateSource(
        Guid workspaceId,
        Guid sourceId,
        JiraSourceRequest body,
        IJiraSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.UpdateAsync(new WorkspaceId(workspaceId), new JiraSourceId(sourceId), body.ToInput(), ct);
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
        IJiraSourceService sources,
        CancellationToken ct)
    {
        var result = await sources.DeleteAsync(new WorkspaceId(workspaceId), new JiraSourceId(sourceId), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            _ => Results.StatusCode(500),
        };
    }

    /// <param name="ApiToken">Required on create. Omit or leave empty on update to keep the stored token.</param>
    public sealed record JiraSourceRequest(
        string SiteUrl,
        string Email,
        string ProjectKey,
        string? AcceptanceCriteriaFieldId,
        bool? Enabled,
        string? ApiToken)
    {
        public JiraSourceInput ToInput() => new(
            SiteUrl ?? string.Empty,
            Email ?? string.Empty,
            ProjectKey ?? string.Empty,
            AcceptanceCriteriaFieldId ?? string.Empty,
            Enabled ?? true,
            ApiToken);
    }
}
