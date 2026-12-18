using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Jira;

namespace CodebaseIntelligence.IntegrationTests.Requirements;

public sealed class IssueReaderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly RequirementSearchFilter NoFilter = new(null, null);

    private async Task<IReadOnlyList<RequirementHitRow>> SearchAsync(
        WorkspaceId ws,
        string text,
        RequirementSearchFilter? filter = null,
        string? exactKey = null,
        RequirementCursor? after = null,
        int take = 100)
    {
        await using var db = postgres.CreateContext();
        return await new IssueReader(db).SearchAsync(ws, filter ?? NoFilter, RequirementTestData.TsQuery(text), exactKey, after, take, Ct);
    }

    [Fact]
    public async Task Workspace_isolation_every_read_returns_only_the_callers_rows()
    {
        var a = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        var b = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        await RequirementTestData.SaveIssuesAsync(postgres, a, Ct, RequirementTestData.Issue("PAY-1", "ledger in A", criteria: ["ledger rule A"], comments: ["ledger comment A"]));
        await RequirementTestData.SaveIssuesAsync(postgres, b, Ct, RequirementTestData.Issue("PAY-1", "ledger in B", criteria: ["ledger rule B"], comments: ["ledger comment B"]));

        await using var db = postgres.CreateContext();
        var reader = new IssueReader(db);

        var issueA = await reader.GetByKeyAsync(a, "PAY-1", Ct);
        Assert.Equal("ledger in A", issueA!.Summary);
        var issueB = await reader.GetByKeyAsync(b, "PAY-1", Ct);

        Assert.Equal("ledger rule A", Assert.Single(await reader.GetCriteriaAsync(a, issueA.Id, Ct)).Text);
        Assert.Empty(await reader.GetCriteriaAsync(a, issueB!.Id, Ct));
        Assert.Equal("ledger comment A", Assert.Single(await reader.GetCommentsAsync(a, issueA.Id, 10, Ct)).Body);
        Assert.Empty(await reader.GetCommentsAsync(a, issueB.Id, 10, Ct));
        Assert.Equal("ledger in A", Assert.Single(await reader.GetByKeysAsync(a, ["PAY-1"], Ct)).Summary);
        Assert.Empty(await reader.GetByIdsAsync(a, [issueB.Id], Ct));

        var hits = await SearchAsync(a, "ledger");
        Assert.Equal(2, hits.Count);
        Assert.DoesNotContain(hits, h => h.Snippet.Contains(" B", StringComparison.Ordinal) || h.Title.Contains("in B", StringComparison.Ordinal));
        Assert.Null(await reader.GetByKeyAsync(a, "PAY-2", Ct));
    }

    [Fact]
    public async Task Search_ranks_summary_then_criterion_then_description_then_comment()
    {
        var ws = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        await RequirementTestData.SaveIssuesAsync(
            postgres,
            ws,
            Ct,
            RequirementTestData.Issue("PAY-1", summary: "settlement batch"),
            RequirementTestData.Issue("PAY-2", summary: "other", criteria: ["settlement must be daily"]),
            RequirementTestData.Issue("PAY-3", summary: "third", description: "settlement notes"),
            RequirementTestData.Issue("PAY-4", summary: "fourth", comments: ["settlement question"]));

        var hits = await SearchAsync(ws, "settlement");

        Assert.Equal(["PAY-1", "PAY-2", "PAY-3", "PAY-4"], hits.Select(h => h.IssueKey).ToArray());
        Assert.Equal(["summary", "acceptance_criterion", "description", "comment"], hits.Select(h => h.MatchedField).ToArray());
        Assert.Equal(
            [RequirementSourceType.Issue, RequirementSourceType.AcceptanceCriterion, RequirementSourceType.Issue, RequirementSourceType.Issue],
            hits.Select(h => h.SourceType).ToArray());
        Assert.True(hits[0].Score > hits[1].Score && hits[1].Score > hits[2].Score && hits[2].Score > hits[3].Score);
    }

    [Fact]
    public async Task An_issue_matching_in_several_fields_appears_once_with_its_best_field()
    {
        var ws = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        await RequirementTestData.SaveIssuesAsync(
            postgres,
            ws,
            Ct,
            RequirementTestData.Issue("PAY-1", summary: "refund flow", description: "refund details", comments: ["refund?", "refund!"]));

        var hit = Assert.Single(await SearchAsync(ws, "refund"));

        Assert.Equal("summary", hit.MatchedField);
    }

    [Fact]
    public async Task Exact_key_comes_first_even_when_its_text_does_not_match()
    {
        var ws = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        await RequirementTestData.SaveIssuesAsync(
            postgres,
            ws,
            Ct,
            RequirementTestData.Issue("PAY-7", summary: "unrelated words"),
            RequirementTestData.Issue("PAY-8", summary: "pay 7 something"));

        var hits = await SearchAsync(ws, "PAY-7", exactKey: "PAY-7");

        Assert.Equal("PAY-7", hits[0].IssueKey);
        Assert.Equal("key", hits[0].MatchedField);
    }

    [Fact]
    public async Task Keyset_paging_returns_no_duplicate_or_missing_row_and_is_stable()
    {
        var ws = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        var issues = Enumerable.Range(1, 25)
            .Select(i => RequirementTestData.Issue($"PAY-{i}", summary: "checkout step " + i))
            .ToArray();
        await RequirementTestData.SaveIssuesAsync(postgres, ws, Ct, issues);

        var seen = new List<RequirementHitRow>();
        RequirementCursor? after = null;
        var pageSizes = new List<int>();
        while (true)
        {
            var page = await SearchAsync(ws, "checkout", after: after, take: 11);
            var items = page.Take(10).ToList();
            pageSizes.Add(items.Count);
            seen.AddRange(items);
            if (page.Count <= 10)
            {
                break;
            }

            var last = items[^1];
            after = new RequirementCursor(last.Score, (int)last.SourceType, last.Id);
        }

        Assert.Equal([10, 10, 5], pageSizes);
        Assert.Equal(25, seen.Count);
        Assert.Equal(25, seen.Select(h => h.Id).Distinct().Count());

        var all = await SearchAsync(ws, "checkout");
        Assert.Equal(all.Select(h => h.Id), seen.Select(h => h.Id));
    }

    [Fact]
    public async Task Project_and_status_filters_apply_to_issue_criterion_and_comment_hits()
    {
        var ws = await RequirementTestData.NewWorkspaceAsync(postgres, Ct);
        await RequirementTestData.SaveIssuesAsync(
            postgres,
            ws,
            Ct,
            RequirementTestData.Issue("PAY-1", summary: "audit trail", project: "PAY", status: "Done", criteria: ["audit rule"]),
            RequirementTestData.Issue("PAY-2", summary: "audit export", project: "PAY", status: "In Progress"),
            RequirementTestData.Issue("OPS-1", summary: "audit log", project: "OPS", status: "Done", comments: ["audit?"]));

        var pay = await SearchAsync(ws, "audit", new RequirementSearchFilter("PAY", null));
        Assert.All(pay, h => Assert.StartsWith("PAY-", h.IssueKey, StringComparison.Ordinal));
        Assert.Equal(3, pay.Count);

        var done = await SearchAsync(ws, "audit", new RequirementSearchFilter(null, "Done"));
        Assert.DoesNotContain(done, h => h.IssueKey == "PAY-2");
        Assert.Equal(3, done.Count);

        var both = await SearchAsync(ws, "audit", new RequirementSearchFilter("OPS", "Done"));
        Assert.Equal("OPS-1", Assert.Single(both).IssueKey);
    }
}
