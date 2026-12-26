using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.GitHub;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static CodebaseIntelligence.IntegrationTests.Git.GitStoreTestData;

namespace CodebaseIntelligence.IntegrationTests.GitHub;

/// <summary>Whole GitHub sync runs (client, service, real stores) against a fake GitHub that serves a fixed, ascending data set.</summary>
public sealed class GitHubSyncPagingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Token = "test-pat-not-real-paging";

    private sealed record Pr(int Number, DateTimeOffset Updated, string Title);

    private static DateTimeOffset Day(int n) => T1.AddDays(n);

    private static List<Pr> Prs(int count) => Enumerable.Range(1, count).Select(n => new Pr(n, Day(n), "PR " + n)).ToList();

    private sealed class FakeGitHub(IReadOnlyList<Pr> data, int pageSize, HttpStatusCode? failCommits = null) : HttpMessageHandler
    {
        public int PullsRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (!path.EndsWith("/pulls", StringComparison.Ordinal))
            {
                return Task.FromResult(failCommits is { } status
                    ? Json("{}", status)
                    : Json("[{\"sha\":\"" + Sha(int.Parse(path.Split('/')[^2], System.Globalization.CultureInfo.InvariantCulture)) + "\"}]"));
            }

            PullsRequests++;
            var page = int.Parse(HttpUtility.ParseQueryString(request.RequestUri.Query)["page"] ?? "1", System.Globalization.CultureInfo.InvariantCulture);
            var items = data.OrderBy(p => p.Updated).ThenBy(p => p.Number).Skip((page - 1) * pageSize).Take(pageSize);
            var response = Json("[" + string.Join(',', items.Select(Pull)) + "]");
            if (page * pageSize < data.Count)
            {
                response.Headers.TryAddWithoutValidation("Link", "<https://api.github.com/repositories/1/pulls?page=2>; rel=\"next\"");
            }

            return Task.FromResult(response);
        }

        private static string Pull(Pr pr) =>
            JsonSerializer.Serialize(new
            {
                number = pr.Number,
                title = pr.Title,
                state = "open",
                body = "Body " + pr.Number,
                user = new { login = "ada" },
                @base = new { @ref = "main" },
                head = new { @ref = "f" + pr.Number, sha = "h" + pr.Number },
                merged_at = (string?)null,
                created_at = T1,
                updated_at = pr.Updated,
                html_url = "https://github.com/acme/shop/pull/" + pr.Number,
            });

        private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    /// <summary>Fails the commit of the run's transaction, which happens after every pull request row and the cursor were written.</summary>
    private sealed class CommitFaultInterceptor : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("simulated failure after the pull request upserts");
    }

    private sealed class InMemorySecrets(string name) : ISecretStore
    {
        public Task SetAsync(string name1, string value, CancellationToken ct) => Task.CompletedTask;

        public Task<string?> GetAsync(string key, CancellationToken ct) => Task.FromResult(key == name ? Token : null);

        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(key == name);

        public Task<bool> DeleteAsync(string key, CancellationToken ct) => Task.FromResult(false);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<(RepositoryId Repo, GitHubSource Source)> NewSourceAsync()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var source = new GitHubSource
        {
            Id = GitHubSourceId.New(),
            WorkspaceId = ws,
            RepositoryId = repo,
            Owner = "acme",
            Name = "shop",
            Enabled = true,
            CreatedAt = T1,
            UpdatedAt = T1,
        };
        await using var db = postgres.CreateContext();
        await new GitHubSourceStore(db).AddAsync(source, Ct);
        return (repo, source);
    }

    private async Task<GitHubSyncResult> SyncAsync(
        GitHubSource source,
        FakeGitHub github,
        GitHubOptions options,
        IInterceptor? fault = null)
    {
        await using var db = fault is null
            ? postgres.CreateContext()
            : new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).AddInterceptors(fault).Options);
        var client = new GitHubClient(new HttpClient(github), Options.Create(options), NullLogger<GitHubClient>.Instance);
        var service = new GitHubSyncService(client, new PullRequestStore(db), new InMemorySecrets(source.SecretName), new FixedClock(T1.AddDays(100)), NullLogger<GitHubSyncService>.Instance);
        return (await service.SyncAsync(source, Ct))!;
    }

    private async Task<List<int>> NumbersAsync(RepositoryId repo)
    {
        await using var db = postgres.CreateContext();
        return await db.PullRequests.Where(p => p.RepositoryId == repo).Select(p => p.Number).OrderBy(n => n).ToListAsync(Ct);
    }

    private async Task<DateTimeOffset?> CursorAsync(RepositoryId repo)
    {
        await using var db = postgres.CreateContext();
        return (await db.GitHubSyncCheckpoints.SingleOrDefaultAsync(c => c.RepositoryId == repo, Ct))?.UpdatedAtCursor;
    }

    /// <summary>Every stored fact of a repository's pull requests, in a comparable order, to prove two histories end in the same rows.</summary>
    private async Task<List<string>> StateAsync(RepositoryId repo)
    {
        await using var db = postgres.CreateContext();
        var rows = await db.PullRequests.Where(p => p.RepositoryId == repo).OrderBy(p => p.Number)
            .Select(p => $"pr {p.Number} {p.Title} {p.UpdatedAtSource:O}").ToListAsync(Ct);
        var links = await db.PullRequestCommits.Where(l => l.RepositoryId == repo).OrderBy(l => l.Sha)
            .Select(l => $"link {l.Sha}").ToListAsync(Ct);
        var cursor = await CursorAsync(repo);
        return [.. rows, .. links, $"cursor {cursor:O}"];
    }

    private static readonly GitHubOptions TwoByTwo = new() { PageSize = 2, MaxPages = 2 };

    [Fact]
    public async Task Old_page_only_runs_do_not_stop_the_sync()
    {
        var (repo, source) = await NewSourceAsync();
        var data = Prs(7);

        var run1 = await SyncAsync(source, new FakeGitHub(data, 2), TwoByTwo);

        Assert.Equal(new GitHubSyncResult(4, true), run1);
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Equal(Day(4), await CursorAsync(repo));

        var github2 = new FakeGitHub(data, 2);
        var run2 = await SyncAsync(source, github2, TwoByTwo);

        Assert.Equal(new GitHubSyncResult(4, false), run2);
        Assert.Equal(4, github2.PullsRequests);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], await NumbersAsync(repo));
        Assert.Equal(Day(7), await CursorAsync(repo));

        var run3 = await SyncAsync(source, new FakeGitHub(data, 2), TwoByTwo);

        Assert.Equal(new GitHubSyncResult(1, false), run3);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], await NumbersAsync(repo));
        Assert.Equal(Day(7), await CursorAsync(repo));
    }

    [Fact]
    public async Task Capped_run_loses_no_PRs_across_the_next_run_pull_request_cap()
    {
        var (repo, source) = await NewSourceAsync();
        var data = Prs(7);
        var options = new GitHubOptions { PageSize = 100, MaxPullRequestsPerRun = 4 };

        var run1 = await SyncAsync(source, new FakeGitHub(data, 100), options);

        Assert.True(run1.Capped);
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Equal(Day(4), await CursorAsync(repo));

        var run2 = await SyncAsync(source, new FakeGitHub(data, 100), options);

        Assert.False(run2.Capped);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], await NumbersAsync(repo));
        Assert.Equal(Day(7), await CursorAsync(repo));
        await using var db = postgres.CreateContext();
        Assert.Equal(7, await db.PullRequests.Where(p => p.RepositoryId == repo).Select(p => p.Id).Distinct().CountAsync(Ct));
    }

    [Fact]
    public async Task Capped_run_loses_no_PRs_across_the_next_run_page_cap()
    {
        var (repo, source) = await NewSourceAsync();
        var data = Prs(7);

        var run1 = await SyncAsync(source, new FakeGitHub(data, 2), TwoByTwo);

        Assert.True(run1.Capped);
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Equal(Day(4), await CursorAsync(repo));

        var run2 = await SyncAsync(source, new FakeGitHub(data, 2), TwoByTwo);

        Assert.False(run2.Capped);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], await NumbersAsync(repo));
        Assert.Equal(Day(7), await CursorAsync(repo));
        await using var db = postgres.CreateContext();
        Assert.Equal(7, await db.PullRequests.CountAsync(p => p.RepositoryId == repo, Ct));
    }

    [Fact]
    public async Task Capped_run_loses_no_PRs_across_the_next_run_shared_updated_at_at_the_cap_boundary()
    {
        var (repo, source) = await NewSourceAsync();
        var data = new List<Pr>
        {
            new(1, Day(1), "PR 1"), new(2, Day(2), "PR 2"), new(3, Day(3), "PR 3"),
            new(4, Day(4), "PR 4"), new(5, Day(4), "PR 5"), new(6, Day(6), "PR 6"),
        };
        var options = new GitHubOptions { PageSize = 100, MaxPullRequestsPerRun = 4 };

        var run1 = await SyncAsync(source, new FakeGitHub(data, 100), options);

        Assert.True(run1.Capped);
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Equal(Day(4), await CursorAsync(repo));

        var run2 = await SyncAsync(source, new FakeGitHub(data, 100), options);

        Assert.False(run2.Capped);
        Assert.Equal([1, 2, 3, 4, 5, 6], await NumbersAsync(repo));
        Assert.Equal(Day(6), await CursorAsync(repo));
        await using var db = postgres.CreateContext();
        Assert.Equal(1, await db.PullRequests.CountAsync(p => p.RepositoryId == repo && p.Number == 5, Ct));
    }

    [Fact]
    public async Task Cursor_monotonic_a_run_inside_the_overlap_keeps_the_cursor_and_updates_rows_in_place()
    {
        var (repo, source) = await NewSourceAsync();
        await SyncAsync(source, new FakeGitHub(Prs(3), 100), new GitHubOptions());
        Assert.Equal(Day(3), await CursorAsync(repo));
        var renamed = new List<Pr> { new(1, Day(1), "PR 1"), new(2, Day(2), "PR 2"), new(3, Day(3).AddMinutes(-2), "PR 3 renamed") };

        var run = await SyncAsync(source, new FakeGitHub(renamed, 100), new GitHubOptions());

        Assert.Equal(new GitHubSyncResult(1, false), run);
        Assert.Equal(Day(3), await CursorAsync(repo));
        Assert.Equal([1, 2, 3], await NumbersAsync(repo));
        await using var db = postgres.CreateContext();
        var pr3 = await db.PullRequests.SingleAsync(p => p.RepositoryId == repo && p.Number == 3, Ct);
        Assert.Equal("PR 3 renamed", pr3.Title);
        Assert.Equal(Day(3).AddMinutes(-2), pr3.UpdatedAtSource);
    }

    [Fact]
    public async Task Rollback_an_injected_failure_after_the_upserts_leaves_rows_and_cursor_unchanged_and_a_retry_matches_an_uninterrupted_run()
    {
        var (repo, source) = await NewSourceAsync();
        await SyncAsync(source, new FakeGitHub(Prs(2), 100), new GitHubOptions());
        var before = await StateAsync(repo);
        Assert.Equal(["pr 1 PR 1 " + Day(1).ToString("O"), "pr 2 PR 2 " + Day(2).ToString("O")], before.Take(2));
        Assert.Equal(Day(2), await CursorAsync(repo));
        var next = new List<Pr> { new(1, Day(1), "PR 1"), new(2, Day(2), "PR 2 renamed"), new(3, Day(3), "PR 3"), new(4, Day(4), "PR 4") };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SyncAsync(source, new FakeGitHub(next, 100), new GitHubOptions(), new CommitFaultInterceptor()));

        Assert.Equal(before, await StateAsync(repo));
        Assert.Equal([1, 2], await NumbersAsync(repo));
        Assert.Equal(Day(2), await CursorAsync(repo));

        await SyncAsync(source, new FakeGitHub(next, 100), new GitHubOptions());

        var (otherRepo, otherSource) = await NewSourceAsync();
        await SyncAsync(otherSource, new FakeGitHub(Prs(2), 100), new GitHubOptions());
        await SyncAsync(otherSource, new FakeGitHub(next, 100), new GitHubOptions());
        var retried = await StateAsync(repo);
        Assert.Equal(await StateAsync(otherRepo), retried);
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Contains("pr 2 PR 2 renamed " + Day(2).ToString("O"), retried);
        Assert.Equal(Day(4), await CursorAsync(repo));
    }

    [Fact]
    public async Task Rollback_a_403_leaves_rows_and_cursor_unchanged_and_a_retry_matches_an_uninterrupted_run()
    {
        var (repo, source) = await NewSourceAsync();
        await SyncAsync(source, new FakeGitHub(Prs(2), 100), new GitHubOptions());
        var before = await StateAsync(repo);
        var next = Prs(4);

        var ex = await Assert.ThrowsAsync<GitHubApiException>(() =>
            SyncAsync(source, new FakeGitHub(next, 100, HttpStatusCode.Forbidden), new GitHubOptions()));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal(before, await StateAsync(repo));
        Assert.Equal([1, 2], await NumbersAsync(repo));
        Assert.Equal(Day(2), await CursorAsync(repo));

        await SyncAsync(source, new FakeGitHub(next, 100), new GitHubOptions());

        var (otherRepo, otherSource) = await NewSourceAsync();
        await SyncAsync(otherSource, new FakeGitHub(Prs(2), 100), new GitHubOptions());
        await SyncAsync(otherSource, new FakeGitHub(next, 100), new GitHubOptions());
        Assert.Equal(await StateAsync(otherRepo), await StateAsync(repo));
        Assert.Equal([1, 2, 3, 4], await NumbersAsync(repo));
        Assert.Equal(Day(4), await CursorAsync(repo));
    }
}
