using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>Per-project incremental-fetch position. Advanced only in the transaction that stores the fetched issues.</summary>
public sealed class JiraSyncCheckpoint
{
    public required WorkspaceId WorkspaceId { get; init; }
    public required string ProjectKey { get; init; }
    public required DateTimeOffset UpdatedAtCheckpoint { get; set; }
    public required DateTimeOffset CompletedAt { get; set; }
}
