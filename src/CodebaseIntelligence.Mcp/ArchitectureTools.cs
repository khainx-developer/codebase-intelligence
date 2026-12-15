using System.ComponentModel;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CodebaseIntelligence.Mcp;

[McpServerToolType]
internal sealed class ArchitectureTools(
    ICallerContext caller,
    IKnowledgeContextService knowledgeContext,
    IArchitectureService architecture,
    ToolOutcomeRecorder recorder)
{
    [McpServerTool(Name = "get_knowledge_context")]
    [Description("Returns a bounded knowledge context package for a natural-language question.")]
    public async Task<CallToolResult> GetKnowledgeContext(
        [Description("Natural-language question.")] string question,
        [Description("Estimated token budget (default 2000, max 8000).")] int? tokenBudget = null,
        [Description("Optional repository id (GUID).")] string? repositoryId = null,
        [Description("Optional symbol kind filter.")] string? kind = null,
        [Description("Optional source language filter.")] string? language = null,
        [Description("Include proposed AI interpretations when true.")] bool? includeProposed = null,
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

        var req = new KnowledgeContextRequest(
            question,
            tokenBudget,
            repoFilter,
            kind,
            language,
            includeProposed ?? false);
        var result = await knowledgeContext.GetAsync(workspace, req, cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_architecture")]
    [Description("Returns module summaries and dependency edges for a repository or workspace.")]
    public async Task<CallToolResult> GetArchitecture(
        [Description("Optional repository id (GUID).")] string? repositoryId = null,
        [Description("Include proposed AI interpretations when true.")] bool? includeProposed = null,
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

        var req = new ArchitectureRequest(repoFilter, includeProposed ?? false);
        var result = await architecture.GetAsync(workspace, req, cancellationToken);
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
}
