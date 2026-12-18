using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Query;
using Microsoft.EntityFrameworkCore;
using static CodebaseIntelligence.IntegrationTests.Requirements.RequirementTestData;

namespace CodebaseIntelligence.IntegrationTests.Requirements;

public sealed class IssueEdgeReaderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SaveLinksAsync(WorkspaceId ws, params LinkRecord[] links)
    {
        await using var db = postgres.CreateContext();
        await new LinkStore(db).SaveLinksAsync(ws, links, Ct);
    }

    private static LinkRecord CommitMentions(WorkspaceId ws, RepositoryId repo, string sha, string key, bool resolved) =>
        new(
            repo,
            EntityKind.Commit,
            LinkSourceIds.ForCommit(repo.ToString(), sha),
            null,
            RelationshipType.MentionsIssue,
            key,
            resolved ? EntityKind.Issue : null,
            resolved ? IssueId.For(ws, key).Value : null,
            new LinkEvidence(repo.ToString(), EntityKind.Commit, sha, null, sha, 1, 1, key));

    [Fact]
    public async Task Edges_in_both_directions_are_returned_with_their_provenance_and_other_workspaces_are_not()
    {
        var a = await NewWorkspaceAsync(postgres, Ct);
        var b = await NewWorkspaceAsync(postgres, Ct);
        var repoA = await NewRepositoryAsync(postgres, a, Ct);
        var repoB = await NewRepositoryAsync(postgres, b, Ct);
        await SaveIssuesAsync(postgres, a, Ct, Issue("PAY-1", epic: "PAY-100", links: ["PAY-2"]), Issue("PAY-2"), Issue("PAY-3", parent: "PAY-1"));
        await SaveIssuesAsync(postgres, b, Ct, Issue("PAY-1", epic: "PAY-100", links: ["PAY-2"]), Issue("PAY-2"));
        await SaveLinksAsync(a, CommitMentions(a, repoA, "abc123", "PAY-1", true));
        await SaveLinksAsync(b, CommitMentions(b, repoB, "abc123", "PAY-1", true));

        await using var db = postgres.CreateContext();
        var edges = await new IssueLinkReader(db).GetIssueEdgesAsync(a, [IssueId.For(a, "PAY-1")], ["PAY-1"], 100, Ct);

        // Outgoing: EpicOf, LinksTo. Incoming: ParentOf from PAY-3, the commit mention.
        Assert.Equal(4, edges.Count);
        var issue = IssueId.For(a, "PAY-1").Value;
        Assert.All(edges, e => Assert.True(e.SourceId == issue || e.TargetId == issue));

        var mention = Assert.Single(edges, e => e.Type == RelationshipType.MentionsIssue);
        Assert.Equal(Origin.SourceLink, mention.Origin);
        Assert.Equal("PAY-1", mention.LinkEvidence!.JiraKey);
        Assert.Equal("abc123", mention.LinkEvidence.CommitSha);
        Assert.Equal(repoA, mention.RepositoryId);

        var epic = Assert.Single(edges, e => e.Type == RelationshipType.EpicOf);
        Assert.Equal(Origin.SourceSystem, epic.Origin);
        Assert.StartsWith("jira:PAY-1@", epic.Evidence.CommitSha, StringComparison.Ordinal);
        Assert.Null(epic.LinkEvidence);
    }

    [Fact]
    public async Task An_edge_that_still_names_the_issue_key_as_an_external_key_is_returned()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveIssuesAsync(postgres, ws, Ct, Issue("PAY-1"));
        await SaveLinksAsync(ws, CommitMentions(ws, repo, "def456", "PAY-1", false));

        await using var db = postgres.CreateContext();
        var edge = Assert.Single(await new IssueLinkReader(db).GetIssueEdgesAsync(ws, [IssueId.For(ws, "PAY-1")], ["PAY-1"], 100, Ct));

        Assert.Null(edge.TargetId);
        Assert.Equal("PAY-1", edge.TargetExternalKey);
        Assert.Empty(await new IssueLinkReader(db).GetIssueEdgesAsync(ws, [IssueId.For(ws, "PAY-1")], [], 100, Ct));
    }

    [Fact]
    public async Task Outgoing_edges_of_a_source_resolve_the_file_path_and_stay_in_the_workspace()
    {
        var a = await NewWorkspaceAsync(postgres, Ct);
        var b = await NewWorkspaceAsync(postgres, Ct);
        var repoA = await NewRepositoryAsync(postgres, a, Ct);
        var file = await SeedFileAsync(a, repoA, "src/Pay.cs", new string('e', 40));
        var source = LinkSourceIds.ForCommit(repoA.ToString(), "abc123");
        await SaveLinksAsync(
            a,
            new LinkRecord(
                repoA,
                EntityKind.Commit,
                source,
                null,
                RelationshipType.MentionsFile,
                "src/Pay.cs",
                EntityKind.File,
                file.Value,
                new LinkEvidence(repoA.ToString(), EntityKind.Commit, "abc123", null, "abc123", 2, 2, null)));

        await using var db = postgres.CreateContext();
        var reader = new IssueLinkReader(db);
        var edge = Assert.Single(await reader.GetOutgoingEdgesAsync(a, [source], [RelationshipType.MentionsFile], 10, Ct));

        Assert.Equal("src/Pay.cs", edge.TargetPath);
        Assert.Equal(new string('e', 40), edge.TargetCommitSha);
        Assert.Equal((2, 2), (edge.LinkEvidence!.StartLine, edge.LinkEvidence.EndLine));
        Assert.Empty(await reader.GetOutgoingEdgesAsync(b, [source], [RelationshipType.MentionsFile], 10, Ct));
        Assert.Empty(await reader.GetOutgoingEdgesAsync(a, [source], [RelationshipType.MentionsIssue], 10, Ct));
    }

    private async Task<FileId> SeedFileAsync(WorkspaceId ws, RepositoryId repo, string path, string sha)
    {
        await using var db = postgres.CreateContext();
        var id = FileId.For(repo, path, 1);
        db.Files.Add(new SourceFile
        {
            Id = id,
            WorkspaceId = ws,
            RepositoryId = repo,
            Path = path,
            Language = SourceLanguage.CSharp,
            ContentHash = "h",
            CommitSha = sha,
            ValidFromVersion = 1,
        });
        await db.SaveChangesAsync(Ct);
        return id;
    }
}
