using System.ComponentModel;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CodebaseIntelligence.Mcp;

[McpServerToolType]
internal sealed class KnowledgeTools(
    ICallerContext caller,
    IRepositoryService repositories,
    IKnowledgeQueryService knowledgeQuery,
    ToolOutcomeRecorder recorder)
{
    [McpServerTool(Name = "list_repositories")]
    [Description("Lists repositories in the caller's workspace (id, name, default branch).")]
    public async Task<CallToolResult> ListRepositories(CancellationToken cancellationToken)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        var result = await repositories.ListAsync(workspace, cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "search_code")]
    [Description("Exact and full-text symbol search with optional repositoryId, kind and language filters.")]
    public async Task<CallToolResult> SearchCode(
        [Description("Search query text.")] string query,
        [Description("Maximum items to return (1–200).")] int? limit = null,
        [Description("Pagination cursor from a prior page.")] string? cursor = null,
        [Description("Optional repository id (GUID).")] string? repositoryId = null,
        [Description("Optional symbol kind: Project, Module, Namespace, Class, Interface, Struct, Enum, Record, Function, Method, Constructor, Property, Field, Parameter, Endpoint, Test, Package.")] string? kind = null,
        [Description("Optional source language: Unknown, CSharp, TypeScript, JavaScript, Markdown, Json, Xml, Yaml.")] string? language = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        if (!TryParseRepositoryId(repositoryId, out var repoFilter, out var repoError))
        {
            return ToolResultMapper.Invalid(repoError!, recorder);
        }

        if (!TryParseEnum<SymbolKind>(kind, out var kindFilter, out var kindError))
        {
            return ToolResultMapper.Invalid(kindError!, recorder);
        }

        if (!TryParseEnum<SourceLanguage>(language, out var langFilter, out var langError))
        {
            return ToolResultMapper.Invalid(langError!, recorder);
        }

        var filter = new SymbolFilter(repoFilter, kindFilter, langFilter);
        var result = await knowledgeQuery.SearchSymbolsAsync(
            workspace,
            query,
            filter,
            new PageRequest(limit, cursor),
            cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_symbol")]
    [Description("Returns symbol detail with source evidence for a symbol id (GUID).")]
    public async Task<CallToolResult> GetSymbol(
        [Description("Symbol id (GUID).")] string symbolId,
        CancellationToken cancellationToken)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        if (!TryParseSymbolId(symbolId, out var id, out var parseError))
        {
            return ToolResultMapper.Invalid(parseError!, recorder);
        }

        var result = await knowledgeQuery.GetSymbolAsync(workspace, id, cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_dependencies")]
    [Description("Returns outgoing dependencies for a symbol id; optional depth (1–3, default 1) and paging.")]
    public async Task<CallToolResult> GetDependencies(
        [Description("Symbol id (GUID).")] string symbolId,
        [Description("Traversal depth from 1 to 3 (default 1).")] int? depth = null,
        [Description("Maximum edges per page (1–200).")] int? limit = null,
        [Description("Pagination cursor from a prior page.")] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        if (!TryParseSymbolId(symbolId, out var id, out var parseError))
        {
            return ToolResultMapper.Invalid(parseError!, recorder);
        }

        var result = await knowledgeQuery.GetDependenciesAsync(
            workspace,
            id,
            depth,
            new PageRequest(limit, cursor),
            cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    private bool TryResolveWorkspace(out WorkspaceId workspace)
    {
        var identity = caller.Current;
        if (identity is null
            || identity.Kind != ApiKeyKind.Workspace
            || identity.WorkspaceId is not { } ws
            || identity.KeyId is null)
        {
            workspace = default;
            return false;
        }

        workspace = ws;
        return true;
    }

    private static bool TryParseSymbolId(string symbolId, out SymbolId id, out string? error)
    {
        if (!Guid.TryParse(symbolId, out var guid))
        {
            id = default;
            error = "symbolId must be a GUID.";
            return false;
        }

        id = new SymbolId(guid);
        error = null;
        return true;
    }

    private static bool TryParseRepositoryId(string? repositoryId, out RepositoryId? id, out string? error)
    {
        if (string.IsNullOrWhiteSpace(repositoryId))
        {
            id = null;
            error = null;
            return true;
        }

        if (!Guid.TryParse(repositoryId, out var guid))
        {
            id = null;
            error = "repositoryId must be a GUID.";
            return false;
        }

        id = new RepositoryId(guid);
        error = null;
        return true;
    }

    private static bool TryParseEnum<T>(string? value, out T? parsed, out string? error) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            parsed = null;
            error = null;
            return true;
        }

        if (Enum.TryParse<T>(value, ignoreCase: true, out var result) && Enum.IsDefined(result))
        {
            parsed = result;
            error = null;
            return true;
        }

        parsed = null;
        error = $"Invalid {typeof(T).Name} value.";
        return false;
    }
}
