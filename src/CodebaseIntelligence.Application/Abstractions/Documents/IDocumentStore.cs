using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documents;

public interface IDocumentStore
{
    /// <summary>
    /// One transaction. <paramref name="seenPaths"/> is every path found this run, including files skipped for size
    /// or invalid UTF-8; the store treats every snapshot path as seen too. Stored documents of this workspace and
    /// repository whose path is not seen become IsActive = false. Nothing is stored when it fails.
    /// </summary>
    /// <param name="foundAnyFile">
    /// True only when at least one file was read successfully; files skipped for size, invalid UTF-8 or the count
    /// limit do not count. When false and active documents exist, the run is refused and nothing changes.
    /// </param>
    Task SaveRunAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<DocumentSnapshot> documents,
        IReadOnlySet<string> seenPaths,
        bool foundAnyFile,
        CancellationToken ct);
}
