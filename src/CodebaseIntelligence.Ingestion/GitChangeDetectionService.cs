using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

public sealed class GitChangeDetectionService(
    IGitConnector git,
    IGitChangeStore store,
    IOptions<ChangeDetectionOptions> options,
    TimeProvider timeProvider,
    ILogger<GitChangeDetectionService> logger)
{
    public async Task<ChangeDetectionResult> DetectAsync(Repository repo, CancellationToken ct)
    {
        var repositoryId = repo.Id;
        await git.EnsureMirrorAsync(repo.Id, repo.Location, ct);
        var head = await git.ResolveCommitAsync(repo.Id, repo.DefaultBranch, ct);
        var checkpoint = await store.GetCheckpointAsync(repo.WorkspaceId, repo.Id, ct);

        if (checkpoint is null)
        {
            // Q2: record where we are and report no history; commits before the baseline are never backfilled.
            var seed = repo.LastIndexedCommit ?? head;
            var recorded = await store.SetBaselineAsync(repo.WorkspaceId, repo.Id, null, seed, timeProvider.GetUtcNow(), ct);
            return new ChangeDetectionResult(repo.Id, null, recorded ? seed : null, [], false, recorded, false);
        }

        if (string.Equals(checkpoint, head, StringComparison.Ordinal))
        {
            return new ChangeDetectionResult(repo.Id, checkpoint, checkpoint, [], false, false, false);
        }

        if (!await git.IsAncestorAsync(repo.Id, checkpoint, head, ct))
        {
            logger.LogWarning("Checkpoint is no longer an ancestor of the default branch head for repository {RepositoryId}; re-baselining", repositoryId);
            var rebaselined = await store.SetBaselineAsync(repo.WorkspaceId, repo.Id, checkpoint, head, timeProvider.GetUtcNow(), ct);
            return new ChangeDetectionResult(repo.Id, checkpoint, rebaselined ? head : checkpoint, [], false, false, true);
        }

        var range = await git.ListCommitsAsync(repo.Id, checkpoint, head, options.Value.MaxCommitsPerRun, ct);
        if (range.Commits.Count == 0)
        {
            return new ChangeDetectionResult(repo.Id, checkpoint, checkpoint, [], false, false, false);
        }

        var last = range.Commits[^1].Sha;
        var saved = await store.SaveRangeAsync(repo.WorkspaceId, repo.Id, checkpoint, range.Commits, last, timeProvider.GetUtcNow(), ct);
        if (!saved)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Change detection lost the checkpoint race for repository {RepositoryId}; another run owns this range", repositoryId);
            }

            return new ChangeDetectionResult(repo.Id, checkpoint, checkpoint, [], false, false, false);
        }

        var commitCount = range.Commits.Count;
        var truncated = range.Truncated;
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Change detection stored {CommitCount} commits for repository {RepositoryId}; truncated {Truncated}",
                commitCount,
                repositoryId,
                truncated);
        }

        return new ChangeDetectionResult(repo.Id, checkpoint, last, range.Commits, truncated, false, false);
    }
}
