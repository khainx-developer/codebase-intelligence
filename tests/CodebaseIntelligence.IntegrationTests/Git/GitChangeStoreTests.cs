using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Git;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static CodebaseIntelligence.IntegrationTests.Git.GitStoreTestData;

namespace CodebaseIntelligence.IntegrationTests.Git;

public sealed class GitChangeStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<bool> SaveAsync(WorkspaceId ws, RepositoryId repo, string? expected, IReadOnlyList<GitCommitInfo> commits, string newSha)
    {
        await using var db = postgres.CreateContext();
        return await new GitChangeStore(db).SaveRangeAsync(ws, repo, expected, commits, newSha, T1, Ct);
    }

    private async Task<string?> CheckpointAsync(WorkspaceId ws, RepositoryId repo)
    {
        await using var db = postgres.CreateContext();
        return await new GitChangeStore(db).GetCheckpointAsync(ws, repo, Ct);
    }

    private async Task<(int Commits, int Changes)> CountsAsync(RepositoryId repo)
    {
        await using var db = postgres.CreateContext();
        return (await db.GitCommits.CountAsync(c => c.RepositoryId == repo, Ct),
            await db.GitCommitFileChanges.CountAsync(c => c.RepositoryId == repo, Ct));
    }

    [Fact]
    public async Task Save_range_stores_commits_file_changes_and_moves_the_checkpoint_together()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        Assert.True(await new GitChangeStore(postgres.CreateContext()).SetBaselineAsync(ws, repo, null, Sha(0), T1, Ct));

        var commits = new[]
        {
            Commit(1, new GitFileChange("a.cs", null, GitFileChangeType.Added), new GitFileChange("b.cs", "old.cs", GitFileChangeType.Renamed)),
            Commit(2),
        };
        Assert.True(await SaveAsync(ws, repo, Sha(0), commits, Sha(2)));

        Assert.Equal(Sha(2), await CheckpointAsync(ws, repo));
        Assert.Equal((2, 3), await CountsAsync(repo));

        await using var db = postgres.CreateContext();
        var stored = await db.GitCommits.SingleAsync(c => c.RepositoryId == repo && c.Sha == Sha(1), Ct);
        Assert.Equal(GitCommitId.For(repo, Sha(1)), stored.Id);
        Assert.Equal(ws, stored.WorkspaceId);
        Assert.Empty(stored.ParentShas);
        Assert.Equal("Commit 1", stored.Subject);
        Assert.Equal(T1.AddMinutes(1), stored.CommittedAt);
        var rename = await db.GitCommitFileChanges.SingleAsync(c => c.CommitId == stored.Id && c.Path == "b.cs", Ct);
        Assert.Equal("old.cs", rename.OldPath);
        Assert.Equal(GitFileChangeType.Renamed, rename.ChangeType);
        Assert.Equal(GitCommitFileChange.IdFor(stored.Id, "b.cs"), rename.Id);
        var second = await db.GitCommits.SingleAsync(c => c.RepositoryId == repo && c.Sha == Sha(2), Ct);
        Assert.Equal([Sha(1)], second.ParentShas);
    }

    [Fact]
    public async Task A_failure_after_commit_rows_were_written_rolls_everything_back_and_keeps_the_checkpoint()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await using (var setup = postgres.CreateContext())
        {
            Assert.True(await new GitChangeStore(setup).SetBaselineAsync(ws, repo, null, Sha(0), T1, Ct));
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(postgres.ConnectionString)
            .AddInterceptors(new CheckpointUpdateFaultInterceptor())
            .Options;
        await using (var faulty = new AppDbContext(options))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new GitChangeStore(faulty).SaveRangeAsync(ws, repo, Sha(0), [Commit(1), Commit(2)], Sha(2), T1, Ct));
        }

        Assert.Equal(Sha(0), await CheckpointAsync(ws, repo));
        Assert.Equal((0, 0), await CountsAsync(repo));

        // The same range succeeds on retry, so a failed run leaves nothing to clean up.
        Assert.True(await SaveAsync(ws, repo, Sha(0), [Commit(1), Commit(2)], Sha(2)));
        Assert.Equal((2, 2), await CountsAsync(repo));
    }

    [Fact]
    public async Task Repeating_a_range_keeps_row_counts_and_ids()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var commits = new[] { Commit(1), Commit(2) };

        Assert.True(await SaveAsync(ws, repo, null, commits, Sha(2)));
        var first = await CountsAsync(repo);
        await using (var db = postgres.CreateContext())
        {
            Assert.Equal(2, await db.GitCommitFileChanges.CountAsync(c => c.RepositoryId == repo, Ct));
        }

        Assert.True(await SaveAsync(ws, repo, Sha(2), commits, Sha(2)));

        Assert.Equal((2, 2), first);
        Assert.Equal(first, await CountsAsync(repo));
        Assert.Equal(Sha(2), await CheckpointAsync(ws, repo));
    }

    [Fact]
    public async Task A_stale_expected_sha_returns_false_and_writes_nothing()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        Assert.True(await SaveAsync(ws, repo, null, [Commit(1)], Sha(1)));

        var lost = await SaveAsync(ws, repo, Sha(0), [Commit(2), Commit(3)], Sha(3));

        Assert.False(lost);
        Assert.Equal(Sha(1), await CheckpointAsync(ws, repo));
        Assert.Equal((1, 1), await CountsAsync(repo));
    }

    [Fact]
    public async Task Expecting_no_checkpoint_when_one_exists_returns_false()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        Assert.True(await SaveAsync(ws, repo, null, [Commit(1)], Sha(1)));

        Assert.False(await SaveAsync(ws, repo, null, [Commit(2)], Sha(2)));

        Assert.Equal(Sha(1), await CheckpointAsync(ws, repo));
        Assert.Equal((1, 1), await CountsAsync(repo));
    }

    [Fact]
    public async Task Baseline_writes_the_checkpoint_only_and_is_also_compare_and_set()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await using var db = postgres.CreateContext();
        var store = new GitChangeStore(db);

        Assert.True(await store.SetBaselineAsync(ws, repo, null, Sha(5), T1, Ct));
        Assert.False(await store.SetBaselineAsync(ws, repo, Sha(4), Sha(9), T1, Ct));
        Assert.Equal(Sha(5), await store.GetCheckpointAsync(ws, repo, Ct));
        Assert.True(await store.SetBaselineAsync(ws, repo, Sha(5), Sha(9), T1, Ct));

        Assert.Equal(Sha(9), await store.GetCheckpointAsync(ws, repo, Ct));
        Assert.Equal((0, 0), await CountsAsync(repo));
    }

    [Fact]
    public async Task Workspaces_do_not_see_each_others_git_rows()
    {
        var (wsA, repoA) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var (wsB, repoB) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        Assert.True(await SaveAsync(wsA, repoA, null, [Commit(1), Commit(2)], Sha(2)));

        Assert.Null(await CheckpointAsync(wsB, repoB));
        // The checkpoint is keyed by workspace and repository: the wrong workspace never reads or moves it.
        Assert.Null(await CheckpointAsync(wsB, repoA));
        Assert.False(await SaveAsync(wsB, repoA, Sha(2), [Commit(3)], Sha(3)));
        Assert.Equal(Sha(2), await CheckpointAsync(wsA, repoA));

        await using var scopedB = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options,
            new FixedWorkspace(wsB));
        Assert.Empty(await scopedB.GitCommits.ToListAsync(Ct));
        Assert.Empty(await scopedB.GitCommitFileChanges.ToListAsync(Ct));
        Assert.Empty(await scopedB.GitChangeCheckpoints.ToListAsync(Ct));

        await using var scopedA = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options,
            new FixedWorkspace(wsA));
        Assert.Equal(2, await scopedA.GitCommits.CountAsync(Ct));
        Assert.Equal(2, await scopedA.GitCommitFileChanges.CountAsync(Ct));
        Assert.Single(await scopedA.GitChangeCheckpoints.ToListAsync(Ct));
    }
}
