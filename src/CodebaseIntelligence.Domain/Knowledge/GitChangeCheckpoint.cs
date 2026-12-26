using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>Per-repository change-detection position. Advanced only in the transaction that stores the range, by compare-and-set.</summary>
public sealed class GitChangeCheckpoint
{
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required string LastProcessedSha { get; set; }
    public required DateTimeOffset CompletedAt { get; set; }
}
