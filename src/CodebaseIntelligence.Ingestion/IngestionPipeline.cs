using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

public sealed class IngestionPipeline(
    IIngestionStore store,
    IGitConnector git,
    IOptions<IngestionOptions> options,
    TimeProvider time,
    ILogger<IngestionPipeline> logger)
{
    public async Task RunAsync(ClaimedJob job, CancellationToken ct)
    {
        BuildingVersion? version = null;
        try
        {
            await store.SetPhaseAsync(job, IngestionPhase.Fetching, ct);
            await git.EnsureMirrorAsync(job.RepositoryId, job.Location, ct);
            var resolved = await git.ResolveCommitAsync(job.RepositoryId, job.TargetCommitSha, ct);
            if (IsFullObjectId(job.TargetCommitSha)
                && !string.Equals(resolved, job.TargetCommitSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new IngestionPermanentException(
                    $"Target commit {job.TargetCommitSha} does not match resolved commit {resolved}.");
            }

            job = job with { TargetCommitSha = resolved };

            if (string.Equals(resolved, job.LastIndexedCommit, StringComparison.OrdinalIgnoreCase))
            {
                await store.CompleteNoOpAsync(job, ct);
                return;
            }

            version = await store.BeginVersionAsync(job, ct);
            job = job with { KnowledgeVersionId = version.Id, Checkpoint = job.Checkpoint };

            await store.SetPhaseAsync(job, IngestionPhase.Enumerating, ct);
            var listing = await git.ListFilesAsync(job.RepositoryId, resolved, ct);
            var presentPaths = listing.Included.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);

            await store.SetPhaseAsync(job, IngestionPhase.Upserting, ct);
            var batch = new List<GitTreeEntry>(options.Value.BatchSize);
            foreach (var entry in listing.Included)
            {
                if (job.Checkpoint is not null
                    && string.CompareOrdinal(entry.Path, job.Checkpoint) <= 0)
                {
                    continue;
                }

                batch.Add(entry);
                if (batch.Count >= options.Value.BatchSize)
                {
                    await store.UpsertBatchAsync(job, version, batch, ct);
                    job = job with { Checkpoint = batch[^1].Path };
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await store.UpsertBatchAsync(job, version, batch, ct);
                job = job with { Checkpoint = batch[^1].Path };
            }

            await store.SetPhaseAsync(job, IngestionPhase.Closing, ct);
            await store.CloseMissingAsync(job, version, presentPaths, ct);

            await store.SetPhaseAsync(job, IngestionPhase.Publishing, ct);
            await store.PublishAsync(job, version, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (IngestionPermanentException ex)
        {
            logger.LogError(ex, "Permanent ingestion failure for job {JobId}", job.JobId);
            await store.FailAsync(job, version, ex.Message, ct);
        }
        catch (Exception ex)
        {
            if (job.Attempts < options.Value.MaxAttempts)
            {
                var next = time.GetUtcNow()
                    + RetryBackoff.DelayFor(
                        job.Attempts,
                        options.Value.RetryBaseDelay,
                        options.Value.RetryMaxDelay);
                logger.LogWarning(
                    ex,
                    "Transient ingestion failure for job {JobId}; requeue until {NextAttemptAt}",
                    job.JobId,
                    next);
                await store.RequeueAsync(job, ex.Message, next, ct);
            }
            else
            {
                logger.LogError(ex, "Ingestion job {JobId} failed after max attempts", job.JobId);
                await store.FailAsync(job, version, ex.Message, ct);
            }
        }
    }

    private static bool IsFullObjectId(string value) =>
        value.Length is 40 or 64
        && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
