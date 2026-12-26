using System.Net;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.UnitTests.Jira;
using static CodebaseIntelligence.UnitTests.GitHub.GitHubFixtures;

namespace CodebaseIntelligence.UnitTests.GitHub;

public sealed class GitHubClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int PullsRequests(StubHandler handler) =>
        handler.Requests.Count(r => r.RequestUri!.AbsolutePath.EndsWith("/pulls", StringComparison.Ordinal));

    private static (int Number, DateTimeOffset Updated)[] Data(int count, int firstNumber = 1) =>
        Enumerable.Range(0, count).Select(i => (firstNumber + i, Updated(1 + i))).ToArray();

    [Fact]
    public void Default_limits_are_10_pages_of_100_with_500_pull_requests_250_commits_an_8000_character_body_and_a_5_minute_overlap()
    {
        var options = new GitHubOptions();

        Assert.Equal(10, options.MaxPages);
        Assert.Equal(100, options.PageSize);
        Assert.Equal(500, options.MaxPullRequestsPerRun);
        Assert.Equal(250, options.MaxCommitsPerPullRequest);
        Assert.Equal(8000, options.MaxBodyLength);
        Assert.Equal(TimeSpan.FromMinutes(5), options.OverlapWindow);
        Assert.True(GitHubOptions.IsValid(options));
    }

    [Theory]
    [InlineData(0, 100, 500, 250, 8000, 5)]
    [InlineData(10, 0, 500, 250, 8000, 5)]
    [InlineData(10, 101, 500, 250, 8000, 5)]
    [InlineData(10, 100, 0, 250, 8000, 5)]
    [InlineData(10, 100, 500, -1, 8000, 5)]
    [InlineData(10, 100, 500, 250, 0, 5)]
    [InlineData(10, 100, 500, 250, 8000, -1)]
    public void GitHubOptions_validation_rejects_non_positive_caps_and_a_negative_overlap(int pages, int pageSize, int prs, int commits, int body, int overlapMinutes)
    {
        var options = new GitHubOptions
        {
            MaxPages = pages,
            PageSize = pageSize,
            MaxPullRequestsPerRun = prs,
            MaxCommitsPerPullRequest = commits,
            MaxBodyLength = body,
            OverlapWindow = TimeSpan.FromMinutes(overlapMinutes),
        };

        Assert.False(GitHubOptions.IsValid(options));
    }

    [Fact]
    public void A_zero_overlap_is_valid()
    {
        Assert.True(GitHubOptions.IsValid(new GitHubOptions { OverlapWindow = TimeSpan.Zero }));
    }

    [Fact]
    public async Task Only_GET_requests_are_sent_with_a_bearer_token_and_the_documented_ascending_query()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Page(Array([Pull(2, Updated(1)), Pull(1, Updated(2))]), false)
            : GitHubApi.Ok(Commits(["c" + r.Number])));

        var result = await GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.Equal(2, result.PullRequests.Count);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(0, handler.Requests.Count(r => r.Method != HttpMethod.Get));
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal("Bearer", r.Headers.Authorization!.Scheme);
            Assert.Equal(Token, r.Headers.Authorization.Parameter);
        });
        Assert.Equal("/repos/acme/shop/pulls?state=all&sort=updated&direction=asc&per_page=100&page=1", handler.Requests[0].RequestUri!.PathAndQuery);
        Assert.Equal("/repos/acme/shop/pulls/2/commits?per_page=100&page=1", handler.Requests[1].RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task Ascending_request_shape_pages_from_1_upward_with_a_stored_cursor()
    {
        var handler = GitHubApi.Serve(Data(7), 3);

        await GitHubApi.Client(handler, new GitHubOptions { PageSize = 3 }).FetchPullRequestsAsync(Connection(), Updated(2), Ct);

        var pulls = handler.Requests.Where(r => r.RequestUri!.AbsolutePath.EndsWith("/pulls", StringComparison.Ordinal)).ToList();
        Assert.All(pulls, r => Assert.Equal(HttpMethod.Get, r.Method));
        Assert.Equal(
            [
                "/repos/acme/shop/pulls?state=all&sort=updated&direction=asc&per_page=3&page=1",
                "/repos/acme/shop/pulls?state=all&sort=updated&direction=asc&per_page=3&page=2",
                "/repos/acme/shop/pulls?state=all&sort=updated&direction=asc&per_page=3&page=3",
            ],
            pulls.Select(r => r.RequestUri!.PathAndQuery));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 401)]
    [InlineData(HttpStatusCode.Forbidden, 403)]
    [InlineData(HttpStatusCode.TooManyRequests, 429)]
    public async Task Auth_and_rate_limit_failures_throw_with_the_status_code_only(HttpStatusCode status, int code)
    {
        var handler = GitHubApi.Handler(_ => GitHubApi.Status(status));

        var ex = await Assert.ThrowsAsync<GitHubApiException>(() => GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct));

        Assert.Equal(code, ex.StatusCode);
        Assert.Equal($"GitHub returned {code}", ex.Message);
        Assert.DoesNotContain(Token, ex.ToString());
    }

    [Fact]
    public async Task A_failure_while_reading_commits_fails_the_whole_fetch()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(2))]))
            : GitHubApi.Status(HttpStatusCode.Forbidden));

        var ex = await Assert.ThrowsAsync<GitHubApiException>(() => GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct));

        Assert.Equal(403, ex.StatusCode);
    }

    [Fact]
    public async Task Counted_pages_are_bounded_with_a_null_cursor_every_page_counts_so_10_pages_end_the_run()
    {
        var handler = GitHubApi.Serve(Data(40), 3);
        var options = new GitHubOptions { PageSize = 3, MaxPages = 10, MaxPullRequestsPerRun = 1000 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.Equal(10, PullsRequests(handler));
        Assert.Equal(30, result.PullRequests.Count);
        Assert.True(result.Capped);
        Assert.Equal(Updated(30), result.NextCursor);
    }

    [Fact]
    public async Task Free_pages_do_not_count_against_MaxPages()
    {
        // Pages: [1,2] free, [3,4] free (PR 4 equals the cursor), [5,6] and [7] counted.
        var handler = GitHubApi.Serve(Data(7), 2);
        var options = new GitHubOptions { PageSize = 2, MaxPages = 2 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), Updated(4), Ct);

        Assert.Equal(4, PullsRequests(handler));
        Assert.Equal([4, 5, 6, 7], result.PullRequests.Select(p => p.Number));
        Assert.False(result.Capped);
        Assert.Equal(Updated(7), result.NextCursor);
    }

    [Fact]
    public async Task Free_pages_then_new_pages_hit_the_page_cap()
    {
        var handler = GitHubApi.Serve(Data(9), 2);
        var options = new GitHubOptions { PageSize = 2, MaxPages = 2 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), Updated(2), Ct);

        Assert.Equal(3, PullsRequests(handler));
        Assert.Equal([2, 3, 4, 5, 6], result.PullRequests.Select(p => p.Number));
        Assert.True(result.Capped);
        Assert.Equal(Updated(6), result.NextCursor);
    }

    [Fact]
    public async Task Overlap_items_on_a_free_page_are_kept_and_the_page_stays_free()
    {
        var cursor = Updated(100);
        var data = new (int Number, DateTimeOffset Updated)[]
        {
            (1, cursor.AddMinutes(-10)),
            (2, cursor.AddMinutes(-2)),
            (3, cursor.AddHours(1)),
        };
        var handler = GitHubApi.Serve(data, 2);

        // MaxPages 1 only reaches page 2 if page 1 (items at or below the cursor) did not use the budget.
        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 2, MaxPages = 1 }).FetchPullRequestsAsync(Connection(), cursor, Ct);

        Assert.Equal(2, PullsRequests(handler));
        Assert.Equal([2, 3], result.PullRequests.Select(p => p.Number));
        Assert.False(result.Capped);
        Assert.Equal(cursor.AddHours(1), result.NextCursor);
    }

    [Fact]
    public async Task Free_pages_keep_going_until_GitHub_says_stop()
    {
        var handler = GitHubApi.Serve(Data(6), 2);

        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 2, MaxPages = 1 }).FetchPullRequestsAsync(Connection(), Updated(10), Ct);

        Assert.Equal(3, PullsRequests(handler));
        Assert.Empty(result.PullRequests);
        Assert.False(result.Capped);
        Assert.Null(result.NextCursor);
    }

    [Fact]
    public async Task PullRequests_older_than_the_cursor_minus_the_overlap_are_dropped_client_side()
    {
        var handler = GitHubApi.Serve(Data(9), 3);

        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 3 }).FetchPullRequestsAsync(Connection(), Updated(6), Ct);

        Assert.Equal([6, 7, 8, 9], result.PullRequests.Select(p => p.Number));
        Assert.False(result.Capped);
        Assert.Equal(Updated(9), result.NextCursor);
        Assert.Equal(3, PullsRequests(handler));
    }

    [Fact]
    public async Task Overlap_window_re_fetch_keeps_a_pull_request_2_minutes_behind_the_cursor_and_drops_one_10_minutes_behind()
    {
        var cursor = Updated(100);
        var data = new (int Number, DateTimeOffset Updated)[]
        {
            (1, cursor.AddMinutes(-10)),
            (2, cursor.AddMinutes(-2)),
            (3, cursor.AddMinutes(3)),
        };

        var result = await GitHubApi.Client(GitHubApi.Serve(data, 100)).FetchPullRequestsAsync(Connection(), cursor, Ct);

        Assert.Equal([2, 3], result.PullRequests.Select(p => p.Number));
        Assert.Equal(cursor.AddMinutes(3), result.NextCursor);
    }

    [Fact]
    public async Task A_null_cursor_has_no_lower_bound()
    {
        var data = new (int Number, DateTimeOffset Updated)[] { (1, DateTimeOffset.MinValue.AddDays(2)), (2, Updated(1)) };

        var result = await GitHubApi.Client(GitHubApi.Serve(data, 100)).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.Equal([1, 2], result.PullRequests.Select(p => p.Number));
    }

    [Fact]
    public async Task Paging_stops_at_the_pull_request_cap_mid_page()
    {
        var handler = GitHubApi.Serve(Data(9), 3);
        var options = new GitHubOptions { PageSize = 3, MaxPullRequestsPerRun = 4 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.Equal([1, 2, 3, 4], result.PullRequests.Select(p => p.Number));
        Assert.True(result.Capped);
        Assert.Equal(Updated(4), result.NextCursor);
        Assert.Equal(2, PullsRequests(handler));
        Assert.Equal(4, handler.Requests.Count(r => r.RequestUri!.AbsolutePath.EndsWith("/commits", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Short_page_at_the_cap_is_not_treated_as_complete()
    {
        // Page 1 has 100, page 2 has 50 (shorter than PageSize) and GitHub still advertises rel="next".
        var data = Data(150);
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Page(Array(data.Skip((r.Page - 1) * 100).Take(100).Select(d => Pull(d.Number, d.Updated))), hasNext: true)
            : GitHubApi.Ok("[]"));
        var options = new GitHubOptions { PageSize = 100, MaxPages = 10, MaxPullRequestsPerRun = 150 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.True(result.Capped);
        Assert.Equal(150, result.PullRequests.Count);
        Assert.Equal(data[149].Updated, result.NextCursor);
        Assert.Equal(2, PullsRequests(handler));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Short_page_at_the_cap_is_not_treated_as_complete_when_the_cap_cuts_the_last_page_short(bool hasNext)
    {
        // The second page is short (50 < PageSize) and the cap of 130 lands inside it, with items left unkept.
        var data = Data(150);
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Page(Array(data.Skip((r.Page - 1) * 100).Take(r.Page == 1 ? 100 : 50).Select(d => Pull(d.Number, d.Updated))), hasNext: r.Page == 1 || hasNext)
            : GitHubApi.Ok("[]"));
        var options = new GitHubOptions { PageSize = 100, MaxPullRequestsPerRun = 130 };

        var result = await GitHubApi.Client(handler, options).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.True(result.Capped);
        Assert.Equal(130, result.PullRequests.Count);
        Assert.Equal(data[129].Updated, result.NextCursor);
        Assert.Equal(130, result.PullRequests[^1].Number);
    }

    [Fact]
    public async Task Completion_from_GitHubs_signal_a_short_last_page_without_a_next_link_is_not_capped()
    {
        var handler = GitHubApi.Serve(Data(5), 3);

        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 3 }).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.False(result.Capped);
        Assert.Equal(5, result.PullRequests.Count);
        Assert.Equal(2, PullsRequests(handler));
    }

    [Fact]
    public async Task Completion_from_GitHubs_signal_a_full_page_without_a_next_link_is_not_capped_and_needs_no_extra_request()
    {
        var handler = GitHubApi.Serve(Data(3), 3);

        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 3 }).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.False(result.Capped);
        Assert.Equal(3, result.PullRequests.Count);
        Assert.Equal(1, PullsRequests(handler));
    }

    [Fact]
    public async Task Completion_from_GitHubs_signal_a_full_page_followed_by_an_empty_page_is_not_capped()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? r.Page == 1
                ? GitHubApi.Page(Array(Data(3).Select(d => Pull(d.Number, d.Updated))), hasNext: true)
                : GitHubApi.Page("[]", hasNext: false)
            : GitHubApi.Ok("[]"));

        var result = await GitHubApi.Client(handler, new GitHubOptions { PageSize = 3 }).FetchPullRequestsAsync(Connection(), null, Ct);

        Assert.False(result.Capped);
        Assert.Equal(3, result.PullRequests.Count);
        Assert.Equal(2, PullsRequests(handler));
    }

    [Fact]
    public async Task An_empty_first_page_returns_nothing_and_no_cursor()
    {
        var result = await GitHubApi.Client(GitHubApi.Handler(_ => GitHubApi.Ok("[]"))).FetchPullRequestsAsync(Connection(), Updated(3), Ct);

        Assert.Empty(result.PullRequests);
        Assert.False(result.Capped);
        Assert.Null(result.NextCursor);
    }

    [Fact]
    public async Task A_pull_request_keeps_at_most_250_commits()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(1))]))
            : GitHubApi.Ok(Commits(Enumerable.Range(0, 100).Select(i => $"sha-{r.Page}-{i}"))));

        var result = await GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct);

        var shas = Assert.Single(result.PullRequests).CommitShas;
        Assert.Equal(250, shas.Count);
        Assert.Equal("sha-1-0", shas[0]);
        Assert.Equal("sha-3-49", shas[^1]);
        Assert.Equal(3, handler.Requests.Count(r => r.RequestUri!.AbsolutePath.EndsWith("/commits", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_body_over_8000_characters_is_truncated_and_a_short_body_is_kept()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(1), body: new string('x', 9000)), Pull(2, Updated(2), body: "short"), Pull(3, Updated(3), body: null)]))
            : GitHubApi.Ok("[]"));

        var result = (await GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct)).PullRequests;

        Assert.Equal(8000, result[0].Body!.Length);
        Assert.Equal("short", result[1].Body);
        Assert.Null(result[2].Body);
    }

    [Fact]
    public async Task A_pull_request_is_mapped_from_the_GitHub_payload()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(123, Updated(7), body: "Fixes it", login: "ada", mergedAt: "2026-12-02T03:04:05Z")]))
            : GitHubApi.Ok(Commits(["aaa", "bbb"])));

        var pr = Assert.Single((await GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct)).PullRequests);

        Assert.Equal(123, pr.Number);
        Assert.Equal("PR 123", pr.Title);
        Assert.Equal("Fixes it", pr.Body);
        Assert.Equal("closed", pr.State);
        Assert.Equal("ada", pr.Author);
        Assert.Equal("main", pr.BaseRef);
        Assert.Equal("feature/123", pr.HeadRef);
        Assert.Equal("head123", pr.HeadSha);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 3, 4, 5, TimeSpan.Zero), pr.MergedAt);
        Assert.Equal(T0, pr.CreatedAt);
        Assert.Equal(Updated(7), pr.UpdatedAt);
        Assert.Equal("https://github.com/acme/shop/pull/123", pr.HtmlUrl);
        Assert.Equal(["aaa", "bbb"], pr.CommitShas);
    }

    [Fact]
    public async Task A_deleted_author_maps_to_ghost()
    {
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(1), login: null)]))
            : GitHubApi.Ok("[]"));

        var pr = Assert.Single((await GitHubApi.Client(handler).FetchPullRequestsAsync(Connection(), null, Ct)).PullRequests);

        Assert.Equal("ghost", pr.Author);
    }

    [Fact]
    public async Task The_connection_and_the_logs_never_show_the_token()
    {
        var logs = new CapturedLogs();
        var handler = GitHubApi.Handler(r => r.IsPulls
            ? GitHubApi.Ok(Array([Pull(1, Updated(1))]))
            : GitHubApi.Ok(Commits(["a"])));
        await GitHubApi.Client(handler, logs: logs).FetchPullRequestsAsync(Connection(), null, Ct);
        var failing = GitHubApi.Handler(_ => GitHubApi.Status(HttpStatusCode.Forbidden));
        await Assert.ThrowsAsync<GitHubApiException>(() => GitHubApi.Client(failing, logs: logs).FetchPullRequestsAsync(Connection(), null, Ct));

        Assert.DoesNotContain(Token, Connection().ToString());
        Assert.Contains("<redacted>", Connection().ToString());
        Assert.NotEmpty(logs.Lines);
        Assert.All(logs.Lines, line => Assert.DoesNotContain(Token, line));
    }
}
