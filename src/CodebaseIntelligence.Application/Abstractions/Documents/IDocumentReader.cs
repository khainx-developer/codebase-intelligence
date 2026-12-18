using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documents;

/// <summary>Read side of the document tables. Only active documents are visible; a foreign or missing id is simply absent.</summary>
public interface IDocumentReader
{
    Task<DocumentRow?> GetDocumentAsync(WorkspaceId ws, DocumentId id, CancellationToken ct);

    Task<IReadOnlyList<DocumentRow>> GetDocumentsAsync(WorkspaceId ws, IReadOnlyCollection<DocumentId> ids, CancellationToken ct);

    Task<SectionRow?> GetSectionAsync(WorkspaceId ws, DocumentId document, SectionId section, CancellationToken ct);

    /// <summary>
    /// <paramref name="headingPath"/> is the titles of the section's ancestors and the section itself, joined with
    /// <see cref="HeadingPaths.Separator"/>; the untitled root section is not part of it.
    /// </summary>
    Task<SectionRow?> GetSectionByHeadingPathAsync(WorkspaceId ws, DocumentId document, string headingPath, CancellationToken ct);

    /// <summary>Ordered by score descending, then source type, then id.</summary>
    Task<IReadOnlyList<DocumentHitRow>> SearchAsync(
        WorkspaceId ws,
        RepositoryId? repository,
        string tsQuery,
        DocumentCursor? after,
        int take,
        CancellationToken ct);
}

public static class HeadingPaths
{
    public const string Separator = " > ";
}
