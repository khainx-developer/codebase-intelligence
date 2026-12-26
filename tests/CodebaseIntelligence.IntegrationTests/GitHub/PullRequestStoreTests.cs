using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Git;
using CodebaseIntelligence.Infrastructure.GitHub;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Git;
using Microsoft.EntityFrameworkCore;
using static CodebaseIntelligence.IntegrationTests.Git.GitStoreTestData;

namespace CodebaseIntelligence.IntegrationTests.GitHub;

public sealed class PullRequestStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullRequestSnapshot Snapshot(
        int number = 7,
        string title = "Add payments",
        string state = "open",
        DateTimeOffset? updated = null,
        string[]? shas = null,
        string? body = "Body text") =>
        new(number, title, body, state, "ada", "main", "feature/pay", Sha(900 + number), null, T1, updated ?? T1,
            $"https://github.com/acme/shop/pull/{number}", shas ?? [Sha(1), Sha(2)]);

    private async Task SaveAsync(WorkspaceId ws, RepositoryId repo, IReadOnlyList<PullRequestSnapshot> prs, DateTimeOffset? checkpoint = null)
    {
        await using var db = postgres.CreateContext();
        await new PullRequestStore(db).SaveRunAsync(ws, repo, prs, checkpoint ?? T1, T1.AddHours(1), Ct);
    }

    private async Task StoreCommitsAsync(WorkspaceId ws, RepositoryId repo, params int[] numbers)
    {
        await using var db = postgres.CreateContext();
        var saved = await new GitChangeStore(db).SaveRangeAsync(ws, repo, null, numbers.Select(n => Commit(n)).ToList(), Sha(numbers[^1]), T1, Ct);
        Assert.True(saved);
    }

    [Fact]
    public async Task A_pull_request_is_stored_with_source_provenance()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);

        await SaveAsync(ws, repo, [Snapshot(updated: T1.AddDays(1))], T1.AddDays(1));

        await using var db = postgres.CreateContext();
        var pr = await db.PullRequests.SingleAsync(p => p.RepositoryId == repo, Ct);
        Assert.Equal(PullRequestId.For(repo, 7), pr.Id);
        Assert.Equal(ws, pr.WorkspaceId);
        Assert.Equal(7, pr.Number);
        Assert.Equal("#7", pr.Reference);
        Assert.Equal(Origin.SourceSystem, pr.Origin);
        Assert.Equal("https://github.com/acme/shop/pull/7", pr.HtmlUrl);
        Assert.Equal(Sha(907), pr.HeadSha);
        Assert.Equal("Body text", pr.Body);
        Assert.Equal(T1, pr.CreatedAtSource);
        Assert.Equal(T1.AddDays(1), pr.UpdatedAtSource);
        var checkpoint = await db.GitHubSyncCheckpoints.SingleAsync(c => c.RepositoryId == repo, Ct);
        Assert.Equal(T1.AddDays(1), checkpoint.UpdatedAtCursor);
        Assert.Equal(T1.AddHours(1), checkpoint.CompletedAt);
        Assert.Equal(T1.AddDays(1), await new PullRequestStore(db).GetCursorAsync(ws, repo, Ct));
    }

    [Fact]
    public async Task A_changed_pull_request_is_updated_in_place_without_duplicates()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await SaveAsync(ws, repo, [Snapshot(shas: [Sha(1), Sha(2)])]);

        await SaveAsync(ws, repo, [Snapshot(title: "Add payments v2", state: "closed", updated: T1.AddDays(2), shas: [Sha(2), Sha(3)])], T1.AddDays(2));

        await using var db = postgres.CreateContext();
        var pr = await db.PullRequests.SingleAsync(p => p.RepositoryId == repo, Ct);
        Assert.Equal(PullRequestId.For(repo, 7), pr.Id);
        Assert.Equal("Add payments v2", pr.Title);
        Assert.Equal("closed", pr.State);
        Assert.Equal(T1.AddDays(2), pr.UpdatedAtSource);
        var links = await db.PullRequestCommits.Where(l => l.PullRequestId == pr.Id).Select(l => l.Sha).OrderBy(s => s).ToListAsync(Ct);
        Assert.Equal([Sha(2), Sha(3)], links);
        Assert.Single(await db.GitHubSyncCheckpoints.Where(c => c.RepositoryId == repo).ToListAsync(Ct));
        Assert.Equal(T1.AddDays(2), (await db.GitHubSyncCheckpoints.SingleAsync(c => c.RepositoryId == repo, Ct)).UpdatedAtCursor);
    }

    [Fact]
    public async Task Commit_links_resolve_to_stored_commits_and_stay_null_otherwise_without_creating_commit_rows()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await StoreCommitsAsync(ws, repo, 1);

        await SaveAsync(ws, repo, [Snapshot(shas: [Sha(1), Sha(2)])]);

        await using var db = postgres.CreateContext();
        var links = await db.PullRequestCommits.Where(l => l.RepositoryId == repo).OrderBy(l => l.Sha).ToListAsync(Ct);
        Assert.Equal([Sha(1), Sha(2)], links.Select(l => l.Sha));
        Assert.Equal(GitCommitId.For(repo, Sha(1)), links[0].GitCommitId);
        Assert.Null(links[1].GitCommitId);
        Assert.All(links, l => Assert.Equal(ws, l.WorkspaceId));
        Assert.Equal([Sha(1)], await db.GitCommits.Where(c => c.RepositoryId == repo).Select(c => c.Sha).ToListAsync(Ct));
    }

    [Fact]
    public async Task Repeating_a_run_keeps_row_counts()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var run = new[] { Snapshot(7), Snapshot(8, shas: [Sha(3)]) };

        await SaveAsync(ws, repo, run);
        await SaveAsync(ws, repo, run);

        await using var db = postgres.CreateContext();
        Assert.Equal(2, await db.PullRequests.CountAsync(p => p.RepositoryId == repo, Ct));
        Assert.Equal(3, await db.PullRequestCommits.CountAsync(p => p.RepositoryId == repo, Ct));
        Assert.Equal(1, await db.GitHubSyncCheckpoints.CountAsync(p => p.RepositoryId == repo, Ct));
    }

    [Fact]
    public async Task Workspaces_do_not_see_each_others_pull_request_rows()
    {
        var (wsA, repoA) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var (wsB, repoB) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await SaveAsync(wsA, repoA, [Snapshot()]);

        Assert.Null(await new PullRequestStore(postgres.CreateContext()).GetCursorAsync(wsB, repoB, Ct));
        Assert.Null(await new PullRequestStore(postgres.CreateContext()).GetCursorAsync(wsB, repoA, Ct));

        await using var scopedB = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options, new FixedWorkspace(wsB));
        Assert.Empty(await scopedB.PullRequests.ToListAsync(Ct));
        Assert.Empty(await scopedB.PullRequestCommits.ToListAsync(Ct));
        Assert.Empty(await scopedB.GitHubSyncCheckpoints.ToListAsync(Ct));
        Assert.Empty(await scopedB.GitHubSources.ToListAsync(Ct));

        await using var scopedA = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options, new FixedWorkspace(wsA));
        Assert.Single(await scopedA.PullRequests.ToListAsync(Ct));
        Assert.Equal(2, await scopedA.PullRequestCommits.CountAsync(Ct));
        Assert.Single(await scopedA.GitHubSyncCheckpoints.ToListAsync(Ct));
    }

    [Fact]
    public async Task The_same_pull_request_number_in_two_repositories_is_stored_separately()
    {
        var (ws, repo1) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var repo2 = await NewRepoAsync(postgres, ws, Ct);

        await SaveAsync(ws, repo1, [Snapshot(title: "one")]);
        await SaveAsync(ws, repo2, [Snapshot(title: "two")]);

        await using var db = postgres.CreateContext();
        Assert.Equal("one", (await db.PullRequests.SingleAsync(p => p.RepositoryId == repo1, Ct)).Title);
        Assert.Equal("two", (await db.PullRequests.SingleAsync(p => p.RepositoryId == repo2, Ct)).Title);
    }
}
