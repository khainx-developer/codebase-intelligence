using System.Net;
using System.Text;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Jira;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Jira;

public sealed class JiraPipelinePersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Token = "tok-SECRET-0123456789";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FixtureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var token = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["nextPageToken"];
            var file = token switch { "t2" => "search-page2.json", "t3" => "search-page3.json", _ => "search-page1.json" };
            var body = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Jira", file));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task Recorded_jira_run_persists_rows_without_the_token()
    {
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        await using (var seed = postgres.CreateContext())
        {
            seed.Workspaces.Add(workspace);
            await seed.SaveChangesAsync(Ct);
        }

        var options = Options.Create(new JiraOptions
        {
            Enabled = true,
            SiteUrl = "https://example.atlassian.net",
            Email = "a@b.c",
            ApiToken = Token,
            ProjectKeys = ["PAY"],
            AcceptanceCriteriaFieldId = "customfield_10042",
            WorkspaceId = workspace.Id.ToString(),
        });

        for (var run = 0; run < 2; run++)
        {
            await using var db = postgres.CreateContext();
            var service = new JiraSyncService(
                new JiraClient(new HttpClient(new FixtureHandler()), options, TimeProvider.System, NullLogger<JiraClient>.Instance),
                new IssueNormalizer(NullLogger<IssueNormalizer>.Instance),
                new IssueStore(db, TimeProvider.System),
                options,
                TimeProvider.System,
                NullLogger<JiraSyncService>.Instance);
            await service.SyncProjectAsync(workspace.Id, "PAY", Ct);
        }

        await using var check = postgres.CreateContext();
        Assert.Equal(4, await check.Issues.CountAsync(i => i.WorkspaceId == workspace.Id, Ct));
        Assert.Equal(3, await check.AcceptanceCriteria.CountAsync(i => i.WorkspaceId == workspace.Id, Ct));
        Assert.Equal(2, await check.IssueComments.CountAsync(i => i.WorkspaceId == workspace.Id, Ct));
        Assert.Equal(4, await check.Relationships.CountAsync(r => r.WorkspaceId == workspace.Id, Ct));

        const string Select = """SELECT row_to_json(t)::text AS "Value" FROM """;
        const string Where = """ t WHERE t."WorkspaceId" = {0}""";
        string[] queries =
        [
            Select + "issues" + Where,
            Select + "acceptance_criteria" + Where,
            Select + "issue_comments" + Where,
            Select + "relationships" + Where,
            Select + "jira_sync_checkpoints" + Where,
        ];
        foreach (var query in queries)
        {
            var rows = await check.Database.SqlQueryRaw<string>(query, workspace.Id.Value).ToListAsync(Ct);
            Assert.NotEmpty(rows);
            Assert.All(rows, row =>
            {
                Assert.DoesNotContain(Token, row, StringComparison.Ordinal);
                Assert.DoesNotContain("a@b.c", row, StringComparison.Ordinal);
            });
        }
    }
}
