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

    /// <summary>
    /// Type symbols that are current in the repository and whose name is one of <paramref name="names"/>: name to the
    /// distinct paths of the files that declare it. A name declared in several files maps to several paths.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTypeSymbolFilePathsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyCollection<string> names,
        CancellationToken ct);

    /// <summary>The active document at <paramref name="sourcePath"/>, or null.</summary>
    Task<LinkDocumentInfo?> GetDocumentAsync(WorkspaceId workspace, RepositoryId repository, string sourcePath, CancellationToken ct);

    /// <summary>
    /// One transaction. Validates every record's evidence before writing anything, forces Origin.SourceLink, inserts
    /// missing rows and refreshes the target of existing rows. Returns the number of rows inserted or refreshed.
    /// </summary>
    Task<int> SaveLinksAsync(WorkspaceId workspace, IReadOnlyList<LinkRecord> links, CancellationToken ct);

    /// <summary>
    /// Inserts candidate rows that do not exist yet; an existing row keeps its evidence, so a re-run changes nothing.
    /// Validates every record before writing anything. Returns the number of rows inserted.
    /// </summary>
    Task<int> SaveCandidatesAsync(WorkspaceId workspace, IReadOnlyList<CandidateLinkRecord> candidates, CancellationToken ct);

    /// <summary>Current source chunks of the repository in the languages that have comment syntax the scanner knows.</summary>
    Task<IReadOnlyList<SourceChunkText>> GetCurrentSourceChunksAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    /// <summary>Candidate links of one issue, in this workspace only.</summary>
    Task<IReadOnlyList<CandidateLinkRow>> GetCandidateLinksAsync(WorkspaceId workspace, string issueKey, CancellationToken ct);
}
