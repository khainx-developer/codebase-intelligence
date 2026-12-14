using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Api.Endpoints;

public static class QueryEndpoints
{
    public static IEndpointRouteBuilder MapQueryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("").RequireAuthorization(Auth.ApiKeyAuth.WorkspacePolicy);

        group.MapGet("/workspaces/{workspaceId:guid}/symbols", FindSymbols);
        group.MapGet("/workspaces/{workspaceId:guid}/symbols/search", SearchSymbols);
        group.MapGet("/workspaces/{workspaceId:guid}/symbols/{symbolId:guid}", GetSymbol);
        group.MapGet("/workspaces/{workspaceId:guid}/symbols/{symbolId:guid}/dependencies", GetDependencies);
        group.MapGet("/workspaces/{workspaceId:guid}/files", FindFiles);

        return app;
    }

    private static async Task<IResult> FindSymbols(
        Guid workspaceId,
        string? name,
        string? qualifiedName,
        Guid? repositoryId,
        SymbolKind? kind,
        SourceLanguage? language,
        int? limit,
        string? cursor,
        IKnowledgeQueryService query,
        CancellationToken ct)
    {
        var filter = new SymbolFilter(
            repositoryId is { } r ? new RepositoryId(r) : null,
            kind,
            language);
        var result = await query.FindSymbolsAsync(
            new WorkspaceId(workspaceId),
            name,
            qualifiedName,
            filter,
            new PageRequest(limit, cursor),
            ct);
        return MapPage(result);
    }

    private static async Task<IResult> SearchSymbols(
        Guid workspaceId,
        string q,
        Guid? repositoryId,
        SymbolKind? kind,
        SourceLanguage? language,
        int? limit,
        string? cursor,
        IKnowledgeQueryService query,
        CancellationToken ct)
    {
        var filter = new SymbolFilter(
            repositoryId is { } r ? new RepositoryId(r) : null,
            kind,
            language);
        var result = await query.SearchSymbolsAsync(
            new WorkspaceId(workspaceId),
            q,
            filter,
            new PageRequest(limit, cursor),
            ct);
        return MapPage(result);
    }

    private static async Task<IResult> FindFiles(
        Guid workspaceId,
        string? q,
        Guid? repositoryId,
        SourceLanguage? language,
        int? limit,
        string? cursor,
        IKnowledgeQueryService query,
        CancellationToken ct)
    {
        var filter = new FileFilter(repositoryId is { } r ? new RepositoryId(r) : null, language);
        var result = await query.FindFilesAsync(
            new WorkspaceId(workspaceId),
            q,
            filter,
            new PageRequest(limit, cursor),
            ct);
        return MapPage(result);
    }

    private static async Task<IResult> GetSymbol(
        Guid workspaceId,
        Guid symbolId,
        IKnowledgeQueryService query,
        CancellationToken ct)
    {
        var result = await query.GetSymbolAsync(new WorkspaceId(workspaceId), new SymbolId(symbolId), ct);
        return result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> GetDependencies(
        Guid workspaceId,
        Guid symbolId,
        int? depth,
        int? limit,
        string? cursor,
        IKnowledgeQueryService query,
        CancellationToken ct)
    {
        var result = await query.GetDependenciesAsync(
            new WorkspaceId(workspaceId),
            new SymbolId(symbolId),
            depth,
            new PageRequest(limit, cursor),
            ct);
        return MapPage(result);
    }

    private static IResult MapPage<T>(ServiceResult<Page<T>> result) =>
        result.Outcome switch
        {
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Invalid => Results.BadRequest(new { error = result.Error }),
            _ => Results.StatusCode(500),
        };
}
