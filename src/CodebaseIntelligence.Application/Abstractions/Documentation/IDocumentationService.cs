using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documentation;

public interface IDocumentationService
{
    Task<ServiceResult<Page<DocumentationHit>>> SearchDocumentationAsync(
        WorkspaceId ws,
        string query,
        RepositoryId? repository,
        PageRequest page,
        CancellationToken ct);

    /// <summary>Exactly one of <paramref name="section"/> and <paramref name="headingPath"/> is required.</summary>
    Task<ServiceResult<DocumentSectionView>> GetDocumentSectionAsync(
        WorkspaceId ws,
        DocumentId document,
        SectionId? section,
        string? headingPath,
        CancellationToken ct);
}
