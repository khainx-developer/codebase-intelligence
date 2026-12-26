using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.IntegrationTests.Support;

public sealed class FaultInjectingIngestionStore(IIngestionStore inner) : IIngestionStore
{
    public int UpsertBatchCallCount { get; private set; }

    public int? CancelAfterUpsertBatchNumber { get; set; }

    public bool ThrowTransientOnUpsert { get; set; }

    public bool ThrowTransientOnPublish { get; set; }

    public bool ThrowPermanentOnUpsert { get; set; }

    public Task<ClaimedJob?> ClaimNextAsync(TimeSpan leaseTimeout, int maxAttempts, CancellationToken ct) =>
        inner.ClaimNextAsync(leaseTimeout, maxAttempts, ct);

    public Task SetPhaseAsync(ClaimedJob job, IngestionPhase phase, CancellationToken ct) =>
        inner.SetPhaseAsync(job, phase, ct);

    public Task SetTargetCommitAsync(ClaimedJob job, string commitSha, CancellationToken ct) =>
        inner.SetTargetCommitAsync(job, commitSha, ct);

    public Task CompleteNoOpAsync(ClaimedJob job, CancellationToken ct) =>
        inner.CompleteNoOpAsync(job, ct);

    public Task<BuildingVersion> BeginVersionAsync(ClaimedJob job, CancellationToken ct) =>
        inner.BeginVersionAsync(job, ct);

    public async Task UpsertBatchAsync(
        ClaimedJob job,
        BuildingVersion version,
        IReadOnlyList<GitTreeEntry> batch,
        CancellationToken ct)
    {
        UpsertBatchCallCount++;
        if (ThrowTransientOnUpsert)
        {
            throw new IOException("simulated transient upsert failure");
        }

        if (ThrowPermanentOnUpsert)
        {
            throw new IngestionPermanentException("simulated unique constraint violation during file upsert.");
        }

        await inner.UpsertBatchAsync(job, version, batch, ct);
        if (CancelAfterUpsertBatchNumber == UpsertBatchCallCount)
        {
            throw new OperationCanceledException("simulated cancel after batch commit");
        }
    }

    public Task CloseMissingAsync(ClaimedJob job, BuildingVersion version, IReadOnlySet<string> presentPaths, CancellationToken ct) =>
        inner.CloseMissingAsync(job, version, presentPaths, ct);

    public Task<bool> NeedsAnalysisAsync(ClaimedJob job, CancellationToken ct) =>
        inner.NeedsAnalysisAsync(job, ct);

    public Task PublishAsync(ClaimedJob job, BuildingVersion version, CodeExtractionResult extraction, CancellationToken ct)
    {
        if (ThrowTransientOnPublish)
        {
            throw new IOException("simulated transient publish failure");
        }

        return inner.PublishAsync(job, version, extraction, ct);
    }

    public Task RequeueAsync(ClaimedJob job, string errorMessage, DateTimeOffset nextAttemptAt, CancellationToken ct) =>
        inner.RequeueAsync(job, errorMessage, nextAttemptAt, ct);

    public Task FailAsync(ClaimedJob job, BuildingVersion? version, string errorMessage, CancellationToken ct) =>
        inner.FailAsync(job, version, errorMessage, ct);
}
