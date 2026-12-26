using System.Net;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.GitHub;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static CodebaseIntelligence.IntegrationTests.Git.GitStoreTestData;

namespace CodebaseIntelligence.IntegrationTests.Git;

/// <summary>A GitHub run against the real stores: AC15 (a failed run keeps the checkpoint) and AC13 (the PAT is in no table).</summary>
public sealed class GitHubSyncCheckpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Token = "test-pat-not-real-integration";

    private static readonly string[] NewTables =
    [
        "git_commits", "git_commit_file_changes", "git_change_checkpoints",
        "pull_requests", "pull_request_commits", "github_sources", "github_sync_checkpoints",
    ];

    private static string Pull(int number, DateTimeOffset updated) =>
        JsonSerializer.Serialize(new
        {
            number,
            title = "PR " + number,
            state = "open",
            body = "Body " + number,
            user = new { login = "ada" },
            @base = new { @ref = "main" },
            head = new { @ref = "f" + number, sha = "h" + number },
            merged_at = (string?)null,
            created_at = T1,
            updated_at = updated,
            html_url = "https://github.com/acme/shop/pull/" + number,
        });

    private static async Task<(WorkspaceId Ws, RepositoryId Repo, GitHubSource Source, InMemorySecrets Secrets)> NewSourceAsync(PostgresFixture postgres)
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
        await using (var db = postgres.CreateContext())
        {
            await new GitHubSourceStore(db).AddAsync(source, Ct);
        }

        var secrets = new InMemorySecrets();
        secrets.Values[source.SecretName] = Token;
        return (ws, repo, source, secrets);
    }

    private async Task<GitHubSyncResult?> SyncAsync(GitHubSource source, InMemorySecrets secrets, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        await using var db = postgres.CreateContext();
        var client = new GitHubClient(new HttpClient(new RespondingHandler(respond)), Options.Create(new GitHubOptions()), NullLogger<GitHubClient>.Instance);
        var service = new GitHubSyncService(client, new PullRequestStore(db), secrets, new FixedClock(T1.AddDays(30)), NullLogger<GitHubSyncService>.Instance);
        return await service.SyncAsync(source, Ct);
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Healthy(HttpRequestMessage request, params int[] numbers) =>
        request.RequestUri!.AbsolutePath.EndsWith("/pulls", StringComparison.Ordinal)
            ? Json("[" + string.Join(',', numbers.Select(n => Pull(n, T1.AddDays(n)))) + "]")
            : Json("[{\"sha\":\"" + Sha(1) + "\"}]");

    [Fact]
    public async Task A_403_on_the_first_run_stores_nothing_and_creates_no_checkpoint()
    {
        var (ws, repo, source, secrets) = await NewSourceAsync(postgres);

        var ex = await Assert.ThrowsAsync<GitHubApiException>(() => SyncAsync(source, secrets, _ => Json("{\"message\":\"" + Token + "\"}", HttpStatusCode.Forbidden)));

        Assert.Equal(403, ex.StatusCode);
        await using var db = postgres.CreateContext();
        Assert.Empty(await db.GitHubSyncCheckpoints.Where(c => c.RepositoryId == repo).ToListAsync(Ct));
        Assert.Empty(await db.PullRequests.Where(p => p.RepositoryId == repo).ToListAsync(Ct));
        Assert.Null(await new PullRequestStore(db).GetCursorAsync(ws, repo, Ct));
    }

    [Fact]
    public async Task A_403_after_a_good_run_leaves_the_checkpoint_and_rows_unchanged()
    {
        var (ws, repo, source, secrets) = await NewSourceAsync(postgres);
        Assert.Equal(2, (await SyncAsync(source, secrets, r => Healthy(r, 3, 2)))!.PullRequests);
        DateTimeOffset? before;
        await using (var db = postgres.CreateContext())
        {
            before = await new PullRequestStore(db).GetCursorAsync(ws, repo, Ct);
        }

        Assert.Equal(T1.AddDays(3), before);

        await Assert.ThrowsAsync<GitHubApiException>(() => SyncAsync(source, secrets, r =>
            r.RequestUri!.AbsolutePath.EndsWith("/pulls", StringComparison.Ordinal)
                ? Json("[" + Pull(9, T1.AddDays(9)) + "]")
                : Json("{}", HttpStatusCode.Forbidden)));

        await using var after = postgres.CreateContext();
        var checkpoint = await after.GitHubSyncCheckpoints.SingleAsync(c => c.RepositoryId == repo, Ct);
        Assert.Equal(T1.AddDays(3), checkpoint.UpdatedAtCursor);
        Assert.Equal(T1.AddDays(30), checkpoint.CompletedAt);
        Assert.Equal([2, 3], await after.PullRequests.Where(p => p.RepositoryId == repo).Select(p => p.Number).OrderBy(n => n).ToListAsync(Ct));
    }

    [Fact]
    public async Task Syncing_twice_creates_no_duplicates_and_the_token_is_in_no_new_table()
    {
        var (_, repo, source, secrets) = await NewSourceAsync(postgres);

        await SyncAsync(source, secrets, r => Healthy(r, 3, 2));
        await SyncAsync(source, secrets, r => Healthy(r, 3, 2));

        await using var db = postgres.CreateContext();
        Assert.Equal(2, await db.PullRequests.CountAsync(p => p.RepositoryId == repo, Ct));
        Assert.Equal(2, await db.PullRequestCommits.CountAsync(p => p.RepositoryId == repo, Ct));
        foreach (var table in NewTables)
        {
            // Table names come from the constant list above, never from input.
#pragma warning disable EF1002
            var rows = await db.Database.SqlQueryRaw<string>($"SELECT row_to_json(t)::text AS \"Value\" FROM {table} t").ToListAsync(Ct);
#pragma warning restore EF1002
            Assert.All(rows, row => Assert.DoesNotContain(Token, row));
        }

        Assert.Single(await db.GitHubSources.Where(s => s.RepositoryId == repo).ToListAsync(Ct));
    }

    private sealed class RespondingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class InMemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];

        public Task SetAsync(string name, string value, CancellationToken ct)
        {
            Values[name] = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string name, CancellationToken ct) => Task.FromResult(Values.GetValueOrDefault(name));

        public Task<bool> ExistsAsync(string name, CancellationToken ct) => Task.FromResult(Values.ContainsKey(name));

        public Task<bool> DeleteAsync(string name, CancellationToken ct) => Task.FromResult(Values.Remove(name));
    }
}
