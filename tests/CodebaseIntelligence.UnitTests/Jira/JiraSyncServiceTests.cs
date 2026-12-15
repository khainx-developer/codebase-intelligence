using System.Net;
using CodebaseIntelligence.Connectors.Jira;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class JiraSyncServiceTests
{
    private static string Jql(HttpRequestMessage request) =>
        System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["jql"] ?? string.Empty;

    private static HttpResponseMessage Page3(HttpRequestMessage _) => StubHandler.Json(JiraFixtures.Read("search-page3.json"));

    [Fact]
    public async Task First_run_has_no_updated_filter_and_stores_the_checkpoint()
    {
        var handler = new StubHandler(Page3);
        var jira = new JiraHarness(handler);

        await jira.RunAsync();

        Assert.DoesNotContain("updated >=", Jql(handler.Requests[0]), StringComparison.Ordinal);
        Assert.Equal(1, jira.Store.SaveCalls);
        Assert.Equal(new DateTimeOffset(2024, 5, 6, 13, 0, 0, TimeSpan.Zero), jira.Store.Checkpoint);
    }

    [Fact]
    public async Task Later_run_filters_on_the_checkpoint_minus_the_overlap()
    {
        var handler = new StubHandler(Page3);
        var store = new FakeIssueStore { Checkpoint = new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero) };
        var jira = new JiraHarness(handler, store);

        await jira.RunAsync();

        Assert.Equal("project = \"PAY\" AND updated >= \"2024-05-01 09:55\" ORDER BY updated ASC", Jql(handler.Requests[0]));
    }

    [Fact]
    public async Task Failed_run_leaves_the_checkpoint_unchanged()
    {
        var checkpoint = new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero);
        var store = new FakeIssueStore { Checkpoint = checkpoint };
        var jira = new JiraHarness(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)), store);

        await Assert.ThrowsAsync<JiraApiException>(jira.RunAsync);

        Assert.Equal(checkpoint, store.Checkpoint);
        Assert.Equal(0, store.SaveCalls);
    }

    [Fact]
    public async Task Run_that_finds_nothing_keeps_the_previous_checkpoint()
    {
        var checkpoint = new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero);
        var store = new FakeIssueStore { Checkpoint = checkpoint };
        var jira = new JiraHarness(new StubHandler(_ => StubHandler.Json("{\"issues\":[],\"isLast\":true}")), store);

        await jira.RunAsync();

        Assert.Equal(checkpoint, store.Checkpoint);
    }

    [Fact]
    public async Task Incomplete_comments_are_fetched_from_the_comment_endpoint()
    {
        var handler = new StubHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/issue/PAY-9/comment", StringComparison.Ordinal)
            ? StubHandler.Json(JiraFixtures.Read("comments-PAY-9.json"))
            : StubHandler.Json(JiraFixtures.Read("search-incomplete-comments.json")));
        var jira = new JiraHarness(handler);

        await jira.RunAsync();

        Assert.Contains(handler.Requests, r => r.RequestUri!.AbsolutePath == "/rest/api/3/issue/PAY-9/comment");
        var saved = Assert.Single(jira.Store.Saved);
        Assert.Equal(["1", "2", "3"], saved.Comments.Select(c => c.JiraCommentId));
    }

    [Fact]
    public async Task Complete_comments_do_not_trigger_a_second_request()
    {
        var handler = new StubHandler(Page3);
        var jira = new JiraHarness(handler);

        await jira.RunAsync();

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Three_page_run_hands_every_issue_to_the_store_once()
    {
        var handler = new StubHandler(r =>
        {
            var token = System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query)["nextPageToken"];
            return StubHandler.Json(JiraFixtures.Read(token switch { "t2" => "search-page2.json", "t3" => "search-page3.json", _ => "search-page1.json" }));
        });
        var jira = new JiraHarness(handler);

        await jira.RunAsync();

        Assert.Equal(["PAY-1", "PAY-2", "PAY-3", "PAY-4"], jira.Store.Saved.Select(i => i.Key));
    }
}
