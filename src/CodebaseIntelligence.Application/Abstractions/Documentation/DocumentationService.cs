using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documentation;

public sealed class DocumentationService(
    IDocumentReader documents,
    ISecretRedactor redactor,
    ContextLimitsOptions limits) : IDocumentationService
{
    // A snippet is a preview; the reader already cuts it, this keeps the service's own bound independent of the reader.
    private const int MaxSnippetChars = 300;

    public async Task<ServiceResult<Page<DocumentationHit>>> SearchDocumentationAsync(
        WorkspaceId ws,
        string query,
        RepositoryId? repository,
        PageRequest page,
        CancellationToken ct)
    {
        if (!SearchQuery.TryParse(query, out var parsed, out var parseError))
        {
            return new(ServiceOutcome.Invalid, null, parseError);
        }

        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var tsQuery = parsed!.ToTsQuery();
        var fingerprint = $"docs:{ws.Value}:{tsQuery}:{repository?.Value}";
        DocumentCursor? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.Rank is not { } rank
                || payload.SourceOrdinal is not { } ordinal
                || payload.EntityId is not { } id)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = new DocumentCursor(rank, ordinal, id);
        }

        var rows = await documents.SearchAsync(ws, repository, tsQuery, after, limit + 1, ct);
        var items = rows.Take(limit).Select(ToHit).ToList();
        string? next = null;
        if (rows.Count > limit)
        {
            var last = rows[limit - 1];
            next = PageCursor.EncodeWithFingerprint(
                new CursorPayload(null, last.Score, null, null, last.Id, (int)last.SourceType),
                fingerprint);
        }

        return new(ServiceOutcome.Ok, new Page<DocumentationHit>(items, next, next is not null, limitWarnings), null);
    }

    public async Task<ServiceResult<DocumentSectionView>> GetDocumentSectionAsync(
        WorkspaceId ws,
        DocumentId document,
        SectionId? section,
        string? headingPath,
        CancellationToken ct)
    {
        var hasPath = !string.IsNullOrWhiteSpace(headingPath);
        if (section is null == !hasPath)
        {
            return new(ServiceOutcome.Invalid, null, "Provide exactly one of sectionId and headingPath.");
        }

        // The section queries join on the document, but an inactive document must read as not found either way.
        if (await documents.GetDocumentAsync(ws, document, ct) is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var row = section is { } id
            ? await documents.GetSectionAsync(ws, document, id, ct)
            : await documents.GetSectionByHeadingPathAsync(ws, document, headingPath!.Trim(), ct);
        if (row is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var text = TextCap.Cap(redactor.Redact(row.Text), limits.MaxSectionTextChars, out var truncated);
        var warnings = new List<string>();
        if (truncated)
        {
            warnings.Add($"section text was truncated to {limits.MaxSectionTextChars} characters.");
        }

        var view = new DocumentSectionView(
            row.DocumentId.Value,
            row.Id.Value,
            redactor.Redact(row.Title),
            text,
            truncated,
            row.Origin,
            new EvidenceRef(null, row.DocumentId.Value, row.Version, row.Id.Value, row.RepositoryId.Value, null, row.SourcePath, row.StartLine, row.EndLine),
            warnings);
        return new(ServiceOutcome.Ok, view, null);
    }

    private DocumentationHit ToHit(DocumentHitRow row) =>
        new(
            row.SourceType.ToString(),
            row.DocumentId,
            row.SectionId,
            redactor.Redact(row.Title),
            row.Path,
            TextCap.Cap(redactor.Redact(row.Snippet), MaxSnippetChars, out _),
            Origin.SourceSystem,
            new EvidenceRef(null, row.DocumentId, row.Version, row.SectionId, row.RepositoryId.Value, null, row.Path, row.StartLine, row.EndLine));
}
