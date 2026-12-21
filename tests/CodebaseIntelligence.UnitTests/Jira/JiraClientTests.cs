using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CodebaseIntelligence.Connectors.Jira;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class JiraClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Query(HttpRequestMessage r, string name)
    {
        var query = System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query);
        return query[name] ?? string.Empty;
    }

    private static HttpResponseMessage Pages(HttpRequestMessage r) => Query(r, "nextPageToken") switch
    {
        "" => StubHandler.Json(JiraFixtures.Read("search-page1.json")),
        "t2" => StubHandler.Json(JiraFixtures.Read("search-page2.json")),
        "t3" => StubHandler.Json(JiraFixtures.Read("search-page3.json")),
        _ => new HttpResponseMessage(HttpStatusCode.BadRequest),
    };

    [Fact]
    public async Task Every_request_carries_the_basic_auth_header()
    {
        var handler = new StubHandler(Pages);
        var jira = new JiraHarness(handler);

        await jira.RunAsync();

        var expected = Convert.ToBase64String(Encoding.UTF8.GetBytes($"a@b.c:{JiraFixtures.Token}"));
        Assert.NotEmpty(handler.Requests);
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal("Basic", r.Headers.Authorization?.Scheme);
            Assert.Equal(expected, r.Headers.Authorization?.Parameter);
        });
    }

    [Fact]
    public async Task Search_requests_every_page_and_returns_each_issue_once()
    {
        var handler = new StubHandler(Pages);
        var jira = new JiraHarness(handler);

        var keys = new List<string>();
        await foreach (var issue in jira.Client.SearchAsync(jira.Connection, JiraFixtures.FieldId, "project = \"PAY\"", Ct))
        {
            keys.Add(issue.GetProperty("key").GetString()!);
        }

        Assert.Equal(["PAY-1", "PAY-2", "PAY-3", "PAY-4"], keys);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(["", "t2", "t3"], handler.Requests.Select(r => Query(r, "nextPageToken")));
        Assert.All(handler.Requests, r => Assert.StartsWith("https://example.atlassian.net/rest/api/3/search/jql", r.RequestUri!.ToString(), StringComparison.Ordinal));
        Assert.Contains(JiraFixtures.FieldId, Query(handler.Requests[0], "fields"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Auth_failure_fails_without_retry_and_persists_nothing(HttpStatusCode status)
    {
        var handler = new StubHandler(_ => StubHandler.Json($"{{\"message\":\"{JiraFixtures.Token}\"}}", status));
        var jira = new JiraHarness(handler);

        var ex = await Assert.ThrowsAsync<JiraAuthException>(jira.RunAsync);

        Assert.Equal((int)status, ex.StatusCode);
        Assert.Single(handler.Requests);
        Assert.Empty(jira.Delays);
        Assert.Equal(0, jira.Store.SaveCalls);
        Assert.DoesNotContain(JiraFixtures.Token, ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Too_many_requests_is_retried_after_the_retry_after_delay()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            if (calls++ == 0)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
                return limited;
            }

            return StubHandler.Json(JiraFixtures.Read("search-page3.json"));
        });
        var jira = new JiraHarness(handler);

        var count = 0;
        await foreach (var _ in jira.Client.SearchAsync(jira.Connection, JiraFixtures.FieldId, "project = \"PAY\"", Ct))
        {
            count++;
        }

        Assert.Equal(1, count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([TimeSpan.FromSeconds(2)], jira.Delays);
    }

    [Fact]
    public async Task Retry_after_is_capped_at_sixty_seconds()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            if (calls++ == 0)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
                return limited;
            }

            return StubHandler.Json(JiraFixtures.Read("search-page3.json"));
        });
        var jira = new JiraHarness(handler);

        await foreach (var _ in jira.Client.SearchAsync(jira.Connection, JiraFixtures.FieldId, "project = \"PAY\"", Ct))
        {
        }

        Assert.Equal([TimeSpan.FromSeconds(60)], jira.Delays);
    }

    [Fact]
    public async Task Server_errors_fail_after_three_attempts_with_exponential_delays()
    {
        var handler = new StubHandler(_ => StubHandler.Json($"{{\"body\":\"{JiraFixtures.Token}\"}}", HttpStatusCode.ServiceUnavailable));
        var jira = new JiraHarness(handler);

        var ex = await Assert.ThrowsAsync<JiraApiException>(jira.RunAsync);

        Assert.Equal(503, ex.StatusCode);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], jira.Delays);
        Assert.Equal(0, jira.Store.SaveCalls);
        Assert.DoesNotContain(JiraFixtures.Token, ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_client_errors_fail_immediately()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        var jira = new JiraHarness(handler);

        var ex = await Assert.ThrowsAsync<JiraApiException>(jira.RunAsync);

        Assert.Equal(400, ex.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Token_never_appears_in_logs_for_successful_or_failing_runs()
    {
        var ok = new JiraHarness(new StubHandler(Pages));
        await ok.RunAsync();

        var limited = new JiraHarness(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)));
        await Assert.ThrowsAsync<JiraApiException>(limited.RunAsync);

        var denied = new JiraHarness(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        await Assert.ThrowsAsync<JiraAuthException>(denied.RunAsync);

        Assert.NotEmpty(ok.Logs.Lines);
        Assert.NotEmpty(limited.Logs.Lines);
        foreach (var line in ok.Logs.Lines.Concat(limited.Logs.Lines).Concat(denied.Logs.Lines))
        {
            Assert.DoesNotContain(JiraFixtures.Token, line, StringComparison.Ordinal);
            Assert.DoesNotContain("a@b.c", line, StringComparison.Ordinal);
        }
    }
}
