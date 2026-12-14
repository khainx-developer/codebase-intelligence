using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Api.Endpoints;

public static class ApiKeyEndpoints
{
    public static IEndpointRouteBuilder MapApiKeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/workspaces/{workspaceId:guid}/api-keys")
            .RequireAuthorization(Auth.ApiKeyAuth.AdminPolicy);

        group.MapPost("", CreateKey);
        group.MapGet("", ListKeys);
        group.MapDelete("/{keyId:guid}", RevokeKey);

        return app;
    }

    private static async Task<IResult> CreateKey(
        Guid workspaceId,
        CreateApiKeyRequest body,
        IApiKeyService keys,
        CancellationToken ct)
    {
        var result = await keys.CreateAsync(new WorkspaceId(workspaceId), body.Name, body.ExpiresAt, ct);
        return result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created(
                $"/workspaces/{workspaceId}/api-keys/{result.Value!.Id.Value}",
                result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> ListKeys(Guid workspaceId, IApiKeyService keys, CancellationToken ct)
    {
        var result = await keys.ListAsync(new WorkspaceId(workspaceId), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> RevokeKey(Guid workspaceId, Guid keyId, IApiKeyService keys, CancellationToken ct)
    {
        var result = await keys.RevokeAsync(new WorkspaceId(workspaceId), new ApiKeyId(keyId), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            _ => Results.StatusCode(500),
        };
    }

    public sealed record CreateApiKeyRequest(string Name, DateTimeOffset? ExpiresAt);
}
