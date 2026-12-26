using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.GitHub;

internal sealed class PullRequestStore(AppDbContext db) : IPullRequestStore
{
    public async Task<DateTimeOffset?> GetCursorAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        await db.GitHubSyncCheckpoints.AsNoTracking()
            .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository)
            .Select(c => c.UpdatedAtCursor)
            .SingleOrDefaultAsync(ct);

    public async Task SaveRunAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<PullRequestSnapshot> pullRequests,
        DateTimeOffset? newCursor,
        DateTimeOffset completedAt,
        CancellationToken ct)
    {
        // A retried page can return a pull request twice; the newest payload wins.
        var latest = pullRequests
            .GroupBy(p => p.Number)
            .Select(g => g.OrderBy(p => p.UpdatedAt).Last())
            .ToList();
        var prIds = latest.ToDictionary(p => p.Number, p => PullRequestId.For(repository, p.Number));
        var idList = prIds.Values.ToList();

        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var existing = await db.PullRequests
            .Where(p => p.WorkspaceId == workspace && p.RepositoryId == repository && idList.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        await db.PullRequestCommits
            .Where(l => l.WorkspaceId == workspace && l.RepositoryId == repository && idList.Contains(l.PullRequestId))
            .ExecuteDeleteAsync(ct);

        var shas = latest.SelectMany(p => p.CommitShas).Distinct(StringComparer.Ordinal).ToList();
        // A commit row exists only when change detection stored it; never create one here.
        var knownCommits = await db.GitCommits
            .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository && shas.Contains(c.Sha))
            .Select(c => new { c.Sha, c.Id })
            .ToDictionaryAsync(c => c.Sha, c => c.Id, StringComparer.Ordinal, ct);

        foreach (var snapshot in latest)
        {
            var id = prIds[snapshot.Number];
            var merged = snapshot.MergedAt?.ToUniversalTime();
            var updated = snapshot.UpdatedAt.ToUniversalTime();

            if (existing.TryGetValue(id, out var pr))
            {
                pr.Title = snapshot.Title;
                pr.Body = snapshot.Body ?? string.Empty;
                pr.State = snapshot.State;
                pr.Author = snapshot.Author;
                pr.BaseRef = snapshot.BaseRef;
                pr.HeadRef = snapshot.HeadRef;
                pr.HeadSha = snapshot.HeadSha;
                pr.MergedAt = merged;
                pr.UpdatedAtSource = updated;
                pr.HtmlUrl = snapshot.HtmlUrl;
            }
            else
            {
                db.PullRequests.Add(new PullRequest
                {
                    Id = id,
                    WorkspaceId = workspace,
                    RepositoryId = repository,
                    Number = snapshot.Number,
                    Title = snapshot.Title,
                    Body = snapshot.Body ?? string.Empty,
                    State = snapshot.State,
                    Author = snapshot.Author,
                    BaseRef = snapshot.BaseRef,
                    HeadRef = snapshot.HeadRef,
                    HeadSha = snapshot.HeadSha,
                    MergedAt = merged,
                    CreatedAtSource = snapshot.CreatedAt.ToUniversalTime(),
                    UpdatedAtSource = updated,
                    HtmlUrl = snapshot.HtmlUrl,
                    Origin = Origin.SourceSystem,
                    Reference = "#" + snapshot.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                });
            }

            foreach (var sha in snapshot.CommitShas.Distinct(StringComparer.Ordinal))
            {
                db.PullRequestCommits.Add(new PullRequestCommit
                {
                    PullRequestId = id,
                    Sha = sha,
                    GitCommitId = knownCommits.TryGetValue(sha, out var commitId) ? commitId : null,
                    WorkspaceId = workspace,
                    RepositoryId = repository,
                });
            }
        }

        var checkpoint = await db.GitHubSyncCheckpoints
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspace && c.RepositoryId == repository, ct);
        var cursor = newCursor?.ToUniversalTime();
        if (checkpoint is null)
        {
            db.GitHubSyncCheckpoints.Add(new GitHubSyncCheckpoint
            {
                WorkspaceId = workspace,
                RepositoryId = repository,
                UpdatedAtCursor = cursor,
                CompletedAt = completedAt.ToUniversalTime(),
            });
        }
        else
        {
            // Monotonic: an overlap-only run must not drag the cursor back behind pull requests already stored.
            if (cursor is { } next && (checkpoint.UpdatedAtCursor is not { } stored || next > stored))
            {
                checkpoint.UpdatedAtCursor = next;
            }

            checkpoint.CompletedAt = completedAt.ToUniversalTime();
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
