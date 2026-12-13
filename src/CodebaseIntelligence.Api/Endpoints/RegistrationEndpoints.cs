using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
namespace CodebaseIntelligence.Api.Endpoints;

/// <summary>Workspace and repository registration. No authentication until M1.5 (workspace path scoping only).</summary>
public static class RegistrationEndpoints
{
    public static IEndpointRouteBuilder MapRegistrationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("");

        group.MapPost("/workspaces", CreateWorkspace);
        group.MapGet("/workspaces/{id:guid}", GetWorkspace);
        group.MapPost("/workspaces/{workspaceId:guid}/repositories", RegisterRepository);
        group.MapGet("/workspaces/{workspaceId:guid}/repositories/{id:guid}", GetRepository);

        return app;
    }

    private static async Task<IResult> CreateWorkspace(
        CreateWorkspaceRequest body,
        IWorkspaceService workspaces,
        CancellationToken ct)
    {
        var result = await workspaces.CreateAsync(body.Name, ct);
        return MapWorkspace(result, createdLocation: result.Outcome == ServiceOutcome.Created
            ? $"/workspaces/{result.Value!.Id.Value}"
            : null);
    }

    private static async Task<IResult> GetWorkspace(Guid id, IWorkspaceService workspaces, CancellationToken ct)
    {
        var result = await workspaces.GetAsync(new WorkspaceId(id), ct);
        return MapWorkspace(result, createdLocation: null);
    }

    private static async Task<IResult> RegisterRepository(
        Guid workspaceId,
        RegisterRepositoryRequest body,
        IRepositoryService repositories,
        CancellationToken ct)
    {
        var result = await repositories.RegisterAsync(
            new WorkspaceId(workspaceId),
            body.Name,
            body.Location,
            body.DefaultBranch,
            ct);

        return MapRepository(
            result,
            createdLocation: result.Outcome == ServiceOutcome.Created
                ? $"/workspaces/{workspaceId}/repositories/{result.Value!.Id.Value}"
                : null);
    }

    private static async Task<IResult> GetRepository(
        Guid workspaceId,
        Guid id,
        IRepositoryService repositories,
        CancellationToken ct)
    {
        var result = await repositories.GetAsync(new WorkspaceId(workspaceId), new RepositoryId(id), ct);
        return MapRepository(result, createdLocation: null);
    }

    private static IResult MapWorkspace(ServiceResult<WorkspaceDto> result, string? createdLocation) =>
        result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created(createdLocation, result.Value),
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };

    private static IResult MapRepository(ServiceResult<RepositoryDto> result, string? createdLocation) =>
        result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created(createdLocation, result.Value),
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };

    public sealed record CreateWorkspaceRequest(string Name);

    public sealed record RegisterRepositoryRequest(string Name, string Location, string DefaultBranch);
}
