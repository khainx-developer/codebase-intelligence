using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class IngestionJob
{
    public required IngestionJobId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required IngestionJobType Type { get; init; }
    public IngestionJobStatus Status { get; set; } = IngestionJobStatus.Queued;
    public required string TargetCommitSha { get; init; }

    /// <summary>Commit the job started from; null for a full index.</summary>
    public string? BaseCommitSha { get; init; }
    public KnowledgeVersionId? KnowledgeVersionId { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Last fully upserted path in ordinal order; null before any batch completes.</summary>
    public string? Checkpoint { get; set; }

    public IngestionPhase Phase { get; set; } = IngestionPhase.None;
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
}
