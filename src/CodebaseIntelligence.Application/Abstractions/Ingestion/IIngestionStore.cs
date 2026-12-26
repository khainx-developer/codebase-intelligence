using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Ingestion;

public sealed record ClaimedJob(
    IngestionJobId JobId,
    WorkspaceId WorkspaceId,
    RepositoryId RepositoryId,
    string Location,
    string TargetCommitSha,
    string? LastIndexedCommit,
    KnowledgeVersionId? KnowledgeVersionId,
    string? Checkpoint,
    int Attempts,
    string DefaultBranch);

public sealed record BuildingVersion(KnowledgeVersionId Id, int Number);

public interface IIngestionStore
{
    Task<ClaimedJob?> ClaimNextAsync(TimeSpan leaseTimeout, int maxAttempts, CancellationToken ct);

    Task SetPhaseAsync(ClaimedJob job, IngestionPhase phase, CancellationToken ct);

    /// <summary>Pins a "latest" job to the commit it resolved to, so a retry cannot drift to a newer one.</summary>
    Task SetTargetCommitAsync(ClaimedJob job, string commitSha, CancellationToken ct);

    Task CompleteNoOpAsync(ClaimedJob job, CancellationToken ct);

    Task<BuildingVersion> BeginVersionAsync(ClaimedJob job, CancellationToken ct);

    Task UpsertBatchAsync(
        ClaimedJob job,
        BuildingVersion version,
        IReadOnlyList<GitTreeEntry> batch,
        CancellationToken ct);

    Task CloseMissingAsync(
        ClaimedJob job,
        BuildingVersion version,
        IReadOnlySet<string> presentPaths,
        CancellationToken ct);

    Task PublishAsync(ClaimedJob job, BuildingVersion version, CodeExtractionResult extraction, CancellationToken ct);

    Task<bool> NeedsAnalysisAsync(ClaimedJob job, CancellationToken ct);

    Task RequeueAsync(ClaimedJob job, string errorMessage, DateTimeOffset nextAttemptAt, CancellationToken ct);

    Task FailAsync(ClaimedJob job, BuildingVersion? version, string errorMessage, CancellationToken ct);
}
