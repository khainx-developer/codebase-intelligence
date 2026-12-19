using System.ComponentModel;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CodebaseIntelligence.Mcp;

[McpServerToolType]
internal sealed class RequirementTools(
    ICallerContext caller,
    IRequirementService requirements,
    ToolOutcomeRecorder recorder)
{
    [McpServerTool(Name = "search_requirements")]
    [Description("Full-text search over Jira issues and acceptance criteria with optional projectKey and status filters.")]
    public async Task<CallToolResult> SearchRequirements(
        [Description("Search query text or an exact issue key.")] string query,
        [Description("Maximum items to return (1–200).")] int? limit = null,
        [Description("Pagination cursor from a prior page.")] string? cursor = null,
        [Description("Optional Jira project key.")] string? projectKey = null,
        [Description("Optional issue status.")] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        var result = await requirements.SearchRequirementsAsync(
            workspace,
            query,
            new RequirementFilter(projectKey, status),
            new PageRequest(limit, cursor),
            cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_issue_context")]
    [Description("Returns a Jira issue with acceptance criteria and linked issues, documents and code, each with evidence.")]
    public async Task<CallToolResult> GetIssueContext(
        [Description("Jira issue key, for example PROJ-123.")] string issueKey,
        [Description("Include issue comments (default false).")] bool includeComments = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        var result = await requirements.GetIssueContextAsync(workspace, issueKey, includeComments, cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_related_issues")]
    [Description("Returns issues related to a Jira issue through stored links, parent and epic edges.")]
    public async Task<CallToolResult> GetRelatedIssues(
        [Description("Jira issue key, for example PROJ-123.")] string issueKey,
        [Description("Maximum items to return (1–200).")] int? limit = null,
        [Description("Pagination cursor from a prior page.")] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        var result = await requirements.GetRelatedIssuesAsync(
            workspace,
            issueKey,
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
}
