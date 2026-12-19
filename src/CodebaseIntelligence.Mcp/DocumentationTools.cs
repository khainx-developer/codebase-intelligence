using System.ComponentModel;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Documentation;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Domain.Common;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CodebaseIntelligence.Mcp;

[McpServerToolType]
internal sealed class DocumentationTools(
    ICallerContext caller,
    IDocumentationService documentation,
    ToolOutcomeRecorder recorder)
{
    [McpServerTool(Name = "search_documentation")]
    [Description("Full-text search over ingested documents and their sections with an optional repositoryId filter.")]
    public async Task<CallToolResult> SearchDocumentation(
        [Description("Search query text.")] string query,
        [Description("Maximum items to return (1–200).")] int? limit = null,
        [Description("Pagination cursor from a prior page.")] string? cursor = null,
        [Description("Optional repository id (GUID).")] string? repositoryId = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        if (!TryParseOptionalGuid(repositoryId, "repositoryId", out var repoGuid, out var repoError))
        {
            return ToolResultMapper.Invalid(repoError!, recorder);
        }

        RepositoryId? repo = repoGuid is { } r ? new RepositoryId(r) : null;
        var result = await documentation.SearchDocumentationAsync(
            workspace,
            query,
            repo,
            new PageRequest(limit, cursor),
            cancellationToken);
        return ToolResultMapper.Map(result, recorder);
    }

    [McpServerTool(Name = "get_document_section")]
    [Description("Returns one document section by sectionId or headingPath (exactly one), with evidence.")]
    public async Task<CallToolResult> GetDocumentSection(
        [Description("Document id (GUID).")] string documentId,
        [Description("Section id (GUID). Provide this or headingPath.")] string? sectionId = null,
        [Description("Heading path of the section. Provide this or sectionId.")] string? headingPath = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveWorkspace(out var workspace))
        {
            return ToolResultMapper.UnexpectedError(recorder);
        }

        if (!TryParseOptionalGuid(documentId, "documentId", out var docGuid, out var docError) || docGuid is null)
        {
            return ToolResultMapper.Invalid(docError ?? "documentId must be a GUID.", recorder);
        }

        if (!TryParseOptionalGuid(sectionId, "sectionId", out var sectionGuid, out var sectionError))
        {
            return ToolResultMapper.Invalid(sectionError!, recorder);
        }

        SectionId? section = sectionGuid is { } s ? new SectionId(s) : null;
        var result = await documentation.GetDocumentSectionAsync(
            workspace,
            new DocumentId(docGuid.Value),
            section,
            string.IsNullOrWhiteSpace(headingPath) ? null : headingPath,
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

    private static bool TryParseOptionalGuid(string? value, string name, out Guid? id, out string? error)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            id = null;
            error = null;
            return true;
        }

        if (!Guid.TryParse(value, out var guid))
        {
            id = null;
            error = $"{name} must be a GUID.";
            return false;
        }

        id = guid;
        error = null;
        return true;
    }
}
