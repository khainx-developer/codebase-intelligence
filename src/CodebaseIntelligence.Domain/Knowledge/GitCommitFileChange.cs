using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class GitCommitFileChange
{
    /// <summary>Deterministic from commit and path.</summary>
    public required Guid Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required GitCommitId CommitId { get; init; }
    public required string Path { get; init; }
    public string? OldPath { get; init; }
    public required GitFileChangeType ChangeType { get; init; }

    public static Guid IdFor(GitCommitId commit, string path) =>
        DeterministicId.From("git-commit-file-change", commit.ToString(), DeterministicId.NormalizePath(path));
}
