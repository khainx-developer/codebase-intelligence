using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Api.Endpoints;

/// <summary>Ingestion job enqueue and status. Secured with workspace API keys.</summary>
public static class IngestionEndpoints
{
    public static IEndpointRouteBuilder MapIngestionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("").RequireAuthorization(Auth.ApiKeyAuth.WorkspacePolicy);

        group.MapPost(
            "/workspaces/{workspaceId:guid}/repositories/{repositoryId:guid}/ingestions",
            EnqueueIngestion);
        group.MapGet(
            "/workspaces/{workspaceId:guid}/repositories/{repositoryId:guid}/ingestions/{jobId:guid}",
            GetIngestionJob);
        group.MapGet(
            "/workspaces/{workspaceId:guid}/repositories/{repositoryId:guid}/ingestions",
            ListIngestionJobs);
        return app;
    }

    private static async Task<IResult> EnqueueIngestion(
        Guid workspaceId,
        Guid repositoryId,
        EnqueueIngestionRequest body,
        IIngestionService ingestion,
        CancellationToken ct)
    {
        var result = await ingestion.EnqueueAsync(
            new WorkspaceId(workspaceId),
            new RepositoryId(repositoryId),
            body.CommitSha,
            ct);

        return MapJob(workspaceId, repositoryId, result);
    }

    private static async Task<IResult> GetIngestionJob(
        Guid workspaceId,
        Guid repositoryId,
        Guid jobId,
        IIngestionService ingestion,
        CancellationToken ct)
    {
        var result = await ingestion.GetJobAsync(
            new WorkspaceId(workspaceId),
            new RepositoryId(repositoryId),
            new IngestionJobId(jobId),
            ct);

        return MapJob(workspaceId, repositoryId, result);
    }

    private static async Task<IResult> ListIngestionJobs(
        Guid workspaceId,
        Guid repositoryId,
        int? limit,
        string? cursor,
        IIngestionService ingestion,
        CancellationToken ct)
    {
        var result = await ingestion.ListJobsAsync(
            new WorkspaceId(workspaceId),
            new RepositoryId(repositoryId),
            new PageRequest(limit, cursor),
            ct);

        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static IResult MapJob(
        Guid workspaceId,
        Guid repositoryId,
        ServiceResult<IngestionJobDto> result)
    {
        return result.Outcome switch
        {
            ServiceOutcome.Created => Results.Created(
                $"/workspaces/{workspaceId}/repositories/{repositoryId}/ingestions/{result.Value!.Id.Value}",
                result.Value),
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Conflict => Results.Conflict(new { error = result.Error }),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    public sealed record EnqueueIngestionRequest(string? CommitSha = null);
}
