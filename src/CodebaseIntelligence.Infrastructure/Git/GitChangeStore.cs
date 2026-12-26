using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodebaseIntelligence.Infrastructure.Git;

internal sealed class GitChangeStore(AppDbContext db) : IGitChangeStore
{
    private const int MaxSubjectLength = 500;
    private const int MaxNameLength = 200;
    private const int MaxEmailLength = 320;

    public async Task<string?> GetCheckpointAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        await db.GitChangeCheckpoints.AsNoTracking()
            .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository)
            .Select(c => c.LastProcessedSha)
            .SingleOrDefaultAsync(ct);

    public async Task<bool> SaveRangeAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? expectedPreviousSha,
        IReadOnlyList<GitCommitInfo> commits,
        string newCheckpointSha,
        DateTimeOffset completedAt,
        CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await InsertMissingAsync(workspace, repository, commits, ct);

        if (!await CompareAndSetAsync(workspace, repository, expectedPreviousSha, newCheckpointSha, completedAt, ct))
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool> SetBaselineAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? expectedPreviousSha,
        string sha,
        DateTimeOffset at,
        CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        if (!await CompareAndSetAsync(workspace, repository, expectedPreviousSha, sha, at, ct))
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        await tx.CommitAsync(ct);
        return true;
    }

    private async Task InsertMissingAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<GitCommitInfo> commits,
        CancellationToken ct)
    {
        var bySha = commits
            .GroupBy(c => c.Sha, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        if (bySha.Count == 0)
        {
            return;
        }

        var commitIds = bySha.Keys.ToDictionary(sha => sha, sha => GitCommitId.For(repository, sha), StringComparer.Ordinal);
        var idList = commitIds.Values.ToList();

        var existingCommits = await db.GitCommits
            .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository && idList.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(ct);
        var existingChanges = await db.GitCommitFileChanges
            .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository && idList.Contains(c.CommitId))
            .Select(c => c.Id)
            .ToHashSetAsync(ct);

        foreach (var (sha, info) in bySha)
        {
            var commitId = commitIds[sha];
            if (!existingCommits.Contains(commitId))
            {
                db.GitCommits.Add(new GitCommit
                {
                    Id = commitId,
                    WorkspaceId = workspace,
                    RepositoryId = repository,
                    Sha = sha,
                    ParentShas = info.ParentShas,
                    AuthorName = Clip(info.AuthorName, MaxNameLength),
                    AuthorEmail = Clip(info.AuthorEmail, MaxEmailLength),
                    AuthoredAt = info.AuthoredAt.ToUniversalTime(),
                    CommittedAt = info.CommittedAt.ToUniversalTime(),
                    Subject = Clip(info.Subject, MaxSubjectLength),
                });
            }

            foreach (var file in info.Files.GroupBy(f => f.Path, StringComparer.Ordinal).Select(g => g.First()))
            {
                var changeId = GitCommitFileChange.IdFor(commitId, file.Path);
                if (existingChanges.Contains(changeId))
                {
                    continue;
                }

                db.GitCommitFileChanges.Add(new GitCommitFileChange
                {
                    Id = changeId,
                    WorkspaceId = workspace,
                    RepositoryId = repository,
                    CommitId = commitId,
                    Path = file.Path,
                    OldPath = file.OldPath,
                    ChangeType = file.ChangeType,
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> CompareAndSetAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? expectedPreviousSha,
        string newSha,
        DateTimeOffset at,
        CancellationToken ct)
    {
        var completed = at.ToUniversalTime();
        if (expectedPreviousSha is not null)
        {
            var updated = await db.GitChangeCheckpoints
                .Where(c => c.WorkspaceId == workspace && c.RepositoryId == repository && c.LastProcessedSha == expectedPreviousSha)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.LastProcessedSha, newSha)
                    .SetProperty(c => c.CompletedAt, completed), ct);
            return updated == 1;
        }

        if (await db.GitChangeCheckpoints.AnyAsync(c => c.WorkspaceId == workspace && c.RepositoryId == repository, ct))
        {
            return false;
        }

        db.GitChangeCheckpoints.Add(new GitChangeCheckpoint
        {
            WorkspaceId = workspace,
            RepositoryId = repository,
            LastProcessedSha = newSha,
            CompletedAt = completed,
        });
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent first run inserted the checkpoint between the check and the insert.
            return false;
        }
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}
