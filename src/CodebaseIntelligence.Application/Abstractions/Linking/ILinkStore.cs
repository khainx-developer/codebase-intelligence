using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Linking;

public interface ILinkStore
{
    /// <summary>Project keys of the workspace's ingested issues and Jira sync checkpoints.</summary>
    Task<IReadOnlySet<string>> GetKnownProjectKeysAsync(WorkspaceId workspace, CancellationToken ct);

    Task<IReadOnlySet<string>> GetExistingIssueKeysAsync(WorkspaceId workspace, IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>Current (not closed) files of the repository whose path equals one of <paramref name="paths"/> exactly; path to file id.</summary>
    Task<IReadOnlyDictionary<string, Guid>> GetIndexedFilesAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyCollection<string> paths,
        CancellationToken ct);

    /// <summary>The active document at <paramref name="sourcePath"/>, or null.</summary>
    Task<LinkDocumentInfo?> GetDocumentAsync(WorkspaceId workspace, RepositoryId repository, string sourcePath, CancellationToken ct);

    /// <summary>
    /// One transaction. Validates every record's evidence before writing anything, forces Origin.SourceLink, inserts
    /// missing rows and refreshes the target of existing rows. Returns the number of rows inserted or refreshed.
    /// </summary>
    Task<int> SaveLinksAsync(WorkspaceId workspace, IReadOnlyList<LinkRecord> links, CancellationToken ct);
}
