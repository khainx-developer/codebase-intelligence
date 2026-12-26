using System.Net;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.UnitTests.Jira;
using static CodebaseIntelligence.UnitTests.GitHub.GitHubFixtures;

namespace CodebaseIntelligence.UnitTests.GitHub;

public sealed class GitHubSyncServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    internal static GitHubSource Source() => new()
    {
        Id = GitHubSourceId.New(),
        WorkspaceId = WorkspaceId.New(),
        RepositoryId = RepositoryId.New(),
        Owner = "acme",
        Name = "shop",
        Enabled = true,
        CreatedAt = Now,
        UpdatedAt = Now,
    };

    private static (GitHubSyncService Service, FakePullRequestStore Store, FakeSecretStore Secrets, CapturedLogs Logs) Build(StubHandler handler, GitHubSource source, bool withToken = true, GitHubOptions? options = null)
    {
        var store = new FakePullRequestStore();
        var secrets = new FakeSecretStore();
        if (withToken)
        {
            secrets.Values[source.SecretName] = Token;
        }

        var logs = new CapturedLogs();
        var service = new GitHubSyncService(GitHubApi.Client(handler, options, logs), store, secrets, new FixedTime(Now), new CapturingLogger<GitHubSyncService>(logs));
        return (service, store, secrets, logs);
    }

    [Fact]
    public async Task Cursor_rule_in_the_sync_service_uncapped_moves_to_the_greatest_fetched_update()
    {
        var source = Source();
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Page(Array([Pull(1, Updated(4)), Pull(2, Updated(9))]), false)
            : GitHubApi.Ok(Commits(["c" + r.Number])));
        var (service, store, _, _) = Build(handler, source);

        var result = await service.SyncAsync(source, Ct);

        Assert.Equal(new GitHubSyncResult(2, false), result);
        Assert.Equal(1, store.SaveCalls);
        Assert.Equal([1, 2], store.Saved.Select(p => p.Number));
        Assert.Equal(Updated(9), store.LastNewCursor);
        Assert.Equal(Updated(9), store.Cursor);
        Assert.Equal(Now, store.LastCompletedAt);
    }

    [Fact]
    public async Task Cursor_rule_in_the_sync_service_capped_moves_to_the_last_fetched_update_not_the_end_of_the_data()
    {
        var source = Source();
        var data = Enumerable.Range(1, 9).Select(i => (i, Updated(i))).ToArray();
        var (service, store, _, _) = Build(GitHubApi.Serve(data, 3), source, options: new GitHubOptions { PageSize = 3, MaxPullRequestsPerRun = 4 });

        var result = await service.SyncAsync(source, Ct);

        Assert.Equal(new GitHubSyncResult(4, true), result);
        Assert.Equal([1, 2, 3, 4], store.Saved.Select(p => p.Number));
        Assert.Equal(Updated(4), store.LastNewCursor);
        Assert.Equal(Updated(4), store.Cursor);
    }

    [Fact]
    public async Task A_second_capped_run_continues_from_the_cursor()
    {
        var source = Source();
        var data = Enumerable.Range(1, 9).Select(i => (i, Updated(i))).ToArray();
        var (service, store, _, _) = Build(GitHubApi.Serve(data, 3), source, options: new GitHubOptions { PageSize = 3, MaxPullRequestsPerRun = 4, OverlapWindow = TimeSpan.Zero });

        await service.SyncAsync(source, Ct);
        store.Saved.Clear();
        await service.SyncAsync(source, Ct);

        Assert.Equal([4, 5, 6, 7], store.Saved.Select(p => p.Number));
        Assert.Equal(Updated(7), store.Cursor);
    }

    [Fact]
    public async Task The_stored_cursor_limits_what_is_fetched()
    {
        var source = Source();
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Page(Array([Pull(1, Updated(2)), Pull(2, Updated(5)), Pull(3, Updated(9))]), false)
            : GitHubApi.Ok("[]"));
        var (service, store, _, _) = Build(handler, source);
        store.Cursor = Updated(5);

        await service.SyncAsync(source, Ct);

        Assert.Equal([2, 3], store.Saved.Select(p => p.Number));
        Assert.Equal(Updated(9), store.Cursor);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_failed_request_stores_nothing_and_leaves_the_checkpoint(HttpStatusCode status)
    {
        var source = Source();
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(9))]))
            : GitHubApi.Status(status));
        var (service, store, _, logs) = Build(handler, source);
        store.Cursor = Updated(1);

        var ex = await Assert.ThrowsAsync<GitHubApiException>(() => service.SyncAsync(source, Ct));

        Assert.Equal((int)status, ex.StatusCode);
        Assert.DoesNotContain(Token, ex.Message);
        Assert.Equal(0, store.SaveCalls);
        Assert.Empty(store.Saved);
        Assert.Equal(Updated(1), store.Cursor);
        Assert.All(logs.Lines, line => Assert.DoesNotContain(Token, line));
    }

    [Fact]
    public async Task A_source_without_a_token_is_skipped_without_any_request()
    {
        var source = Source();
        var handler = GitHubApi.Handler(_ => GitHubApi.Ok("[]"));
        var (service, store, _, _) = Build(handler, source, withToken: false);

        var result = await service.SyncAsync(source, Ct);

        Assert.Null(result);
        Assert.Empty(handler.Requests);
        Assert.Equal(0, store.SaveCalls);
    }

    [Fact]
    public async Task Cursor_rule_in_the_sync_service_an_empty_fetch_passes_a_null_cursor_and_keeps_the_stored_one()
    {
        var source = Source();
        var handler = GitHubApi.Handler(_ => GitHubApi.Ok("[]"));
        var (service, store, _, _) = Build(handler, source);
        store.Cursor = Updated(5);

        var result = await service.SyncAsync(source, Ct);

        Assert.Equal(new GitHubSyncResult(0, false), result);
        Assert.Null(store.LastNewCursor);
        Assert.Equal(Updated(5), store.Cursor);
        Assert.Equal(1, store.SaveCalls);
    }

    [Fact]
    public async Task The_token_is_read_from_the_secret_store_under_the_source_secret_name()
    {
        var source = Source();
        var handler = GitHubApi.Handler(_ => GitHubApi.Ok("[]"));
        var (service, _, secrets, _) = Build(handler, source);
        Assert.Equal("github-source/" + source.Id, source.SecretName);

        await service.SyncAsync(source, Ct);

        Assert.Equal(Token, secrets.Values[source.SecretName]);
        Assert.Equal(Token, Assert.Single(handler.Requests).Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task Free_pages_only_leave_the_stored_cursor_unchanged()
    {
        var source = Source();
        var data = Enumerable.Range(1, 6).Select(i => (i, Updated(i))).ToArray();
        var (service, store, _, _) = Build(GitHubApi.Serve(data, 2), source, options: new GitHubOptions { PageSize = 2, MaxPages = 1 });
        store.Cursor = Updated(10);

        var result = await service.SyncAsync(source, Ct);

        Assert.Equal(new GitHubSyncResult(0, false), result);
        Assert.Null(store.LastNewCursor);
        Assert.Equal(Updated(10), store.Cursor);
    }
}
