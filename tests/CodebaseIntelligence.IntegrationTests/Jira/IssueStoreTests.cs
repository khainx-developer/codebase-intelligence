using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Jira;

public sealed class IssueStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset T1 = new(2024, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IssueSnapshot Snapshot(
        string key = "PAY-1",
        string summary = "Pay by card",
        DateTimeOffset? updated = null,
        string[]? criteria = null,
        string[]? commentIds = null,
        string? epic = "PAY-100",
        string? parent = null,
        string[]? links = null) =>
        new(
            key,
            "PAY",
            "Story",
            "In Progress",
            summary,
            "Description",
            $"https://example.atlassian.net/browse/{key}",
            updated ?? T1,
            criteria ?? ["one", "two", "three"],
            (commentIds ?? ["c1", "c2"]).Select(id => new IssueCommentSnapshot(id, "Ada", T1, "Body " + id)).ToList(),
            epic,
            parent,
            (links ?? ["PAY-5"]).Select(l => new IssueLinkSnapshot(l, "Blocks")).ToList());

    private async Task<WorkspaceId> NewWorkspaceAsync()
    {
        await using var db = postgres.CreateContext();
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(Ct);
        return workspace.Id;
    }

    private async Task SaveAsync(WorkspaceId ws, IReadOnlyList<IssueSnapshot> issues, DateTimeOffset checkpoint, string project = "PAY")
    {
        await using var db = postgres.CreateContext();
        await new IssueStore(db, TimeProvider.System).SaveRunAsync(ws, project, issues, checkpoint, Ct);
    }

    private sealed record Counts(int Issues, int Criteria, int Comments, int Edges, int Checkpoints);

    private async Task<Counts> CountAsync(WorkspaceId ws)
    {
        await using var db = postgres.CreateContext();
        return new Counts(
            await db.Issues.CountAsync(i => i.WorkspaceId == ws, Ct),
            await db.AcceptanceCriteria.CountAsync(i => i.WorkspaceId == ws, Ct),
            await db.IssueComments.CountAsync(i => i.WorkspaceId == ws, Ct),
            await db.Relationships.CountAsync(r => r.WorkspaceId == ws && r.SourceKind == EntityKind.Issue, Ct),
            await db.JiraSyncCheckpoints.CountAsync(c => c.WorkspaceId == ws, Ct));
    }

    private async Task<List<Guid>> IdsAsync(WorkspaceId ws)
    {
        await using var db = postgres.CreateContext();
        var issues = await db.Issues.Where(i => i.WorkspaceId == ws).Select(i => i.Id.Value).ToListAsync(Ct);
        var criteria = await db.AcceptanceCriteria.Where(c => c.WorkspaceId == ws).Select(c => c.Id.Value).ToListAsync(Ct);
        var comments = await db.IssueComments.Where(c => c.WorkspaceId == ws).Select(c => c.Id.Value).ToListAsync(Ct);
        var edges = await db.Relationships.Where(r => r.WorkspaceId == ws && r.SourceKind == EntityKind.Issue).Select(r => r.Id.Value).ToListAsync(Ct);
        return [.. issues.Order(), .. criteria.Order(), .. comments.Order(), .. edges.Order()];
    }

    [Fact]
    public async Task Rerunning_the_same_ingestion_creates_no_duplicates_and_keeps_ids()
    {
        var ws = await NewWorkspaceAsync();
        var snapshots = new[] { Snapshot(), Snapshot("PAY-2", criteria: [], commentIds: [], epic: null, parent: "PAY-1", links: []) };

        await SaveAsync(ws, snapshots, T1);
        var first = await CountAsync(ws);
        var firstIds = await IdsAsync(ws);

        await SaveAsync(ws, snapshots, T1);
        var second = await CountAsync(ws);

        Assert.Equal(new Counts(2, 3, 2, 3, 1), first);
        Assert.Equal(first, second);
        Assert.Equal(firstIds, await IdsAsync(ws));
        Assert.Contains(IssueId.For(ws, "PAY-1").Value, firstIds);

        await using var check = postgres.CreateContext();
        var pay1 = IssueId.For(ws, "PAY-1");
        var criteria = await check.AcceptanceCriteria.Where(c => c.WorkspaceId == ws && c.IssueId == pay1).OrderBy(c => c.Ordinal).ToListAsync(Ct);
        Assert.Equal(["one", "two", "three"], criteria.Select(c => c.Text));
        Assert.All(criteria, c =>
        {
            Assert.Equal("PAY-1", c.Key);
            Assert.Equal("https://example.atlassian.net/browse/PAY-1", c.SourceUrl);
            Assert.Equal(T1, c.FetchedVersion);
            Assert.Equal(Origin.SourceSystem, c.Origin);
        });
        Assert.Equal(AcceptanceCriterionId.For(IssueId.For(ws, "PAY-1"), 0), criteria[0].Id);
    }

    [Fact]
    public async Task Relationships_use_source_system_origin_and_jira_key_evidence()
    {
        var ws = await NewWorkspaceAsync();
        await SaveAsync(ws, [Snapshot(parent: "PAY-7")], T1);

        await using var db = postgres.CreateContext();
        var edges = await db.Relationships.Where(r => r.WorkspaceId == ws).ToListAsync(Ct);

        Assert.Equal(
            [RelationshipType.EpicOf, RelationshipType.ParentOf, RelationshipType.LinksTo],
            new[] { RelationshipType.EpicOf, RelationshipType.ParentOf, RelationshipType.LinksTo }.Where(t => edges.Any(e => e.Type == t)));
        Assert.All(edges, e =>
        {
            Assert.Null(e.RepositoryId);
            Assert.Equal(Origin.SourceSystem, e.Origin);
            Assert.Equal(EntityKind.Issue, e.TargetKind);
            Assert.Equal("jira:PAY-1@2024-05-01T10:00:00Z", e.Evidence.CommitSha);
            Assert.Equal(IssueId.For(ws, "PAY-1").Value, e.SourceId);
        });
        Assert.Equal(IssueId.For(ws, "PAY-100").Value, edges.Single(e => e.Type == RelationshipType.EpicOf).TargetId);
    }

    [Fact]
    public async Task Changed_issue_is_updated_in_place_without_stale_children()
    {
        var ws = await NewWorkspaceAsync();
        await SaveAsync(ws, [Snapshot()], T1);

        var later = T1.AddDays(1);
        await SaveAsync(
            ws,
            [Snapshot(summary: "Pay by card or wallet", updated: later, criteria: ["only"], commentIds: ["c2", "c3"], epic: null, links: [])],
            later);

        await using var db = postgres.CreateContext();
        var issue = await db.Issues.SingleAsync(i => i.WorkspaceId == ws, Ct);
        Assert.Equal(IssueId.For(ws, "PAY-1"), issue.Id);
        Assert.Equal("Pay by card or wallet", issue.Summary);
        Assert.Equal(later, issue.FetchedVersion);
        Assert.Equal(["only"], await db.AcceptanceCriteria.Where(c => c.WorkspaceId == ws).Select(c => c.Text).ToListAsync(Ct));
        Assert.Equal(["c2", "c3"], await db.IssueComments.Where(c => c.WorkspaceId == ws).OrderBy(c => c.JiraCommentId).Select(c => c.JiraCommentId).ToListAsync(Ct));
        Assert.Empty(await db.Relationships.Where(r => r.WorkspaceId == ws).ToListAsync(Ct));
    }

    [Fact]
    public async Task Same_jira_key_in_two_workspaces_is_isolated()
    {
        var a = await NewWorkspaceAsync();
        var b = await NewWorkspaceAsync();
        await SaveAsync(a, [Snapshot(summary: "A's issue")], T1);
        await SaveAsync(b, [Snapshot(summary: "B's issue")], T1);

        Assert.NotEqual(IssueId.For(a, "PAY-1"), IssueId.For(b, "PAY-1"));
        Assert.Equal(new Counts(1, 3, 2, 2, 1), await CountAsync(a));
        Assert.Equal(new Counts(1, 3, 2, 2, 1), await CountAsync(b));

        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options,
            new CurrentWorkspaceScope { WorkspaceId = a });
        var issues = await db.Issues.ToListAsync(Ct);
        Assert.Equal(["A's issue"], issues.Select(i => i.Summary));
        Assert.All(await db.AcceptanceCriteria.ToListAsync(Ct), c => Assert.Equal(a, c.WorkspaceId));
        Assert.All(await db.IssueComments.ToListAsync(Ct), c => Assert.Equal(a, c.WorkspaceId));
        Assert.All(await db.Relationships.Where(r => r.SourceKind == EntityKind.Issue).ToListAsync(Ct), r => Assert.Equal(a, r.WorkspaceId));
        Assert.Equal(T1, await new IssueStore(db, TimeProvider.System).GetCheckpointAsync(a, "PAY", Ct));
        Assert.Null(await new IssueStore(db, TimeProvider.System).GetCheckpointAsync(b, "PAY", Ct));
    }

    [Fact]
    public async Task Failed_save_rolls_back_issues_children_and_checkpoint()
    {
        var ws = await NewWorkspaceAsync();
        await SaveAsync(ws, [Snapshot()], T1);
        var before = await CountAsync(ws);

        // A project key over the column length fails inside the transaction, after the old children were deleted.
        var broken = Snapshot("PAY-2") with { ProjectKey = new string('P', 65) };
        await Assert.ThrowsAnyAsync<Exception>(() => SaveAsync(ws, [Snapshot(summary: "changed", criteria: ["x"]), broken], T1.AddDays(1)));

        Assert.Equal(before, await CountAsync(ws));
        await using var db = postgres.CreateContext();
        Assert.Equal("Pay by card", (await db.Issues.SingleAsync(i => i.WorkspaceId == ws, Ct)).Summary);
        Assert.Equal(3, await db.AcceptanceCriteria.CountAsync(c => c.WorkspaceId == ws, Ct));
        Assert.Equal(T1, await new IssueStore(db, TimeProvider.System).GetCheckpointAsync(ws, "PAY", Ct));
    }

    [Fact]
    public async Task Checkpoint_is_kept_per_workspace_and_project()
    {
        var ws = await NewWorkspaceAsync();
        await SaveAsync(ws, [Snapshot()], T1);
        await SaveAsync(ws, [Snapshot("OPS-1") with { ProjectKey = "OPS" }], T1.AddDays(3), "OPS");
        await SaveAsync(ws, [Snapshot()], T1.AddDays(1));

        await using var db = postgres.CreateContext();
        var store = new IssueStore(db, TimeProvider.System);
        Assert.Equal(T1.AddDays(1), await store.GetCheckpointAsync(ws, "PAY", Ct));
        Assert.Equal(T1.AddDays(3), await store.GetCheckpointAsync(ws, "OPS", Ct));
        Assert.Null(await store.GetCheckpointAsync(ws, "NOPE", Ct));
    }

    [Fact]
    public async Task Schema_has_workspace_columns_unique_issue_key_and_no_pending_model_changes()
    {
        await using var db = postgres.CreateContext();
        string[] tables = ["issues", "acceptance_criteria", "issue_comments", "jira_sync_checkpoints"];

        var notNull = await db.Database
            .SqlQuery<string>($"""SELECT table_name AS "Value" FROM information_schema.columns WHERE column_name = 'WorkspaceId' AND is_nullable = 'NO' AND table_schema = 'public'""")
            .ToListAsync(Ct);
        var indexes = await db.Database
            .SqlQuery<string>($"""SELECT indexdef AS "Value" FROM pg_indexes WHERE tablename = 'issues'""")
            .ToListAsync(Ct);

        Assert.All(tables, t => Assert.Contains(t, notNull));
        Assert.Contains(indexes, i => i.Contains("UNIQUE", StringComparison.Ordinal) && i.Contains("(\"WorkspaceId\", \"Key\")", StringComparison.Ordinal));
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
