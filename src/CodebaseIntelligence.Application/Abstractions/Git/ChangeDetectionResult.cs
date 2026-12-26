using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Git;

public sealed record GitFileChange(string Path, string? OldPath, GitFileChangeType ChangeType);

public sealed record GitCommitInfo(
    string Sha,
    IReadOnlyList<string> ParentShas,
    string AuthorName,
    string AuthorEmail,
    DateTimeOffset AuthoredAt,
    DateTimeOffset CommittedAt,
    string Subject,
    IReadOnlyList<GitFileChange> Files);

/// <param name="Commits">Oldest first.</param>
public sealed record GitCommitRange(IReadOnlyList<GitCommitInfo> Commits, bool Truncated);

public sealed record ChangeDetectionResult(
    RepositoryId RepositoryId,
    string? PreviousSha,
    string? NewCheckpointSha,
    IReadOnlyList<GitCommitInfo> Commits,
    bool Truncated,
    bool BaselineRecorded,
    bool ForcePushDetected);
