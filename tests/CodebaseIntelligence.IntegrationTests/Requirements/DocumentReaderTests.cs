using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Documents;
using static CodebaseIntelligence.IntegrationTests.Requirements.RequirementTestData;

namespace CodebaseIntelligence.IntegrationTests.Requirements;

public sealed class DocumentReaderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SectionSnapshot[] Outline(string loginBody = "Users sign in.", string refreshBody = "Refresh tokens rotate.") =>
    [
        Section(0, null, 0, string.Empty, "Intro text."),
        Section(1, 0, 1, "Login", loginBody),
        Section(2, 1, 2, "Refresh", refreshBody),
        Section(3, 0, 1, "Logout", "Sessions end."),
    ];

    private async Task<IReadOnlyList<DocumentHitRow>> SearchAsync(
        WorkspaceId ws,
        string text,
        RepositoryId? repository = null,
        DocumentCursor? after = null,
        int take = 100)
    {
        await using var db = postgres.CreateContext();
        return await new DocumentReader(db).SearchAsync(ws, repository, TsQuery(text), after, take, Ct);
    }

    [Fact]
    public async Task Workspace_isolation_every_read_returns_only_the_callers_rows()
    {
        var a = await NewWorkspaceAsync(postgres, Ct);
        var b = await NewWorkspaceAsync(postgres, Ct);
        var repoA = await NewRepositoryAsync(postgres, a, Ct);
        var repoB = await NewRepositoryAsync(postgres, b, Ct);
        await SaveDocumentAsync(postgres, a, repoA, "docs/auth.md", Outline("sign in A"), Ct);
        await SaveDocumentAsync(postgres, b, repoB, "docs/auth.md", Outline("sign in B"), Ct);

        var documentA = DocumentId.For(a, repoA, "docs/auth.md");
        var documentB = DocumentId.For(b, repoB, "docs/auth.md");
        var sectionA = SectionId.For(documentA, 1);
        var sectionB = SectionId.For(documentB, 1);

        await using var db = postgres.CreateContext();
        var reader = new DocumentReader(db);

        Assert.NotNull(await reader.GetDocumentAsync(a, documentA, Ct));
        Assert.Null(await reader.GetDocumentAsync(a, documentB, Ct));
        Assert.Equal("sign in A", (await reader.GetSectionAsync(a, documentA, sectionA, Ct))!.Text);
        Assert.Null(await reader.GetSectionAsync(a, documentB, sectionB, Ct));
        Assert.Null(await reader.GetSectionAsync(a, documentA, sectionB, Ct));
        Assert.Equal("sign in A", (await reader.GetSectionByHeadingPathAsync(a, documentA, "Login", Ct))!.Text);
        Assert.Null(await reader.GetSectionByHeadingPathAsync(a, documentB, "Login", Ct));
        Assert.Empty(await reader.GetDocumentsAsync(a, [documentB], Ct));

        var hits = await SearchAsync(a, "sign");
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Equal(documentA.Value, h.DocumentId));
    }

    [Fact]
    public async Task Heading_path_names_the_ancestors_and_skips_the_untitled_root()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentAsync(postgres, ws, repo, "docs/auth.md", Outline(), Ct);
        var document = DocumentId.For(ws, repo, "docs/auth.md");

        await using var db = postgres.CreateContext();
        var reader = new DocumentReader(db);

        Assert.Equal("Refresh tokens rotate.", (await reader.GetSectionByHeadingPathAsync(ws, document, "Login > Refresh", Ct))!.Text);
        Assert.Equal("Sessions end.", (await reader.GetSectionByHeadingPathAsync(ws, document, "Logout", Ct))!.Text);
        Assert.Null(await reader.GetSectionByHeadingPathAsync(ws, document, "Refresh", Ct));
        Assert.Null(await reader.GetSectionByHeadingPathAsync(ws, document, "Missing", Ct));
    }

    [Fact]
    public async Task Repository_filter_excludes_other_repositories()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var one = await NewRepositoryAsync(postgres, ws, Ct);
        var two = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentAsync(postgres, ws, one, "docs/one.md", [Section(0, null, 0, string.Empty, "billing notes")], Ct);
        await SaveDocumentAsync(postgres, ws, two, "docs/two.md", [Section(0, null, 0, string.Empty, "billing rules")], Ct);

        var unfiltered = await SearchAsync(ws, "billing");
        var filtered = await SearchAsync(ws, "billing", one);

        Assert.Equal(2, unfiltered.Count);
        Assert.All(filtered, h => Assert.Equal(one, h.RepositoryId));
        Assert.Single(filtered);
    }

    [Fact]
    public async Task Inactive_documents_are_excluded_from_search_and_lookup()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentAsync(postgres, ws, repo, "docs/auth.md", Outline(), Ct);
        var document = DocumentId.For(ws, repo, "docs/auth.md");
        Assert.NotEmpty(await SearchAsync(ws, "login"));

        await DeactivateDocumentAsync(postgres, ws, Ct);

        await using var db = postgres.CreateContext();
        var reader = new DocumentReader(db);
        Assert.Empty(await SearchAsync(ws, "login"));
        Assert.Null(await reader.GetDocumentAsync(ws, document, Ct));
        Assert.Null(await reader.GetSectionAsync(ws, document, SectionId.For(document, 1), Ct));
        Assert.Null(await reader.GetSectionByHeadingPathAsync(ws, document, "Login", Ct));
        Assert.Empty(await reader.GetDocumentsAsync(ws, [document], Ct));
    }

    [Fact]
    public async Task Search_ranks_a_title_match_above_a_body_match_above_a_path_match()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentsAsync(
            postgres,
            ws,
            repo,
            new Dictionary<string, IReadOnlyList<SectionSnapshot>>
            {
                ["docs/notes.md"] = [Section(0, null, 0, string.Empty, "intro"), Section(1, 0, 1, "Escalation", "who to call"), Section(2, 0, 1, "Contacts", "see the escalation policy")],
                ["docs/escalation.md"] = [Section(0, null, 0, string.Empty, "nothing relevant")],
            },
            Ct);

        var hits = await SearchAsync(ws, "escalation");

        Assert.Equal(["title", "body", "path"], hits.Select(h => h.MatchedField).ToArray());
        Assert.Equal(
            [DocumentSourceType.Section, DocumentSourceType.Section, DocumentSourceType.Document],
            hits.Select(h => h.SourceType).ToArray());
        Assert.Equal("Escalation", hits[0].Title);
        Assert.True(hits[0].Score > hits[1].Score && hits[1].Score > hits[2].Score);
    }

    [Fact]
    public async Task Keyset_paging_returns_no_duplicate_or_missing_row_and_is_stable()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentsAsync(
            postgres,
            ws,
            repo,
            Enumerable.Range(0, 5).ToDictionary(
                i => $"docs/page{i}.md",
                _ => (IReadOnlyList<SectionSnapshot>)[Section(0, null, 0, string.Empty, "intro"), .. Enumerable.Range(1, 5).Select(s => Section(s, 0, 1, "Deploy " + s, "steps"))]),
            Ct);

        var seen = new List<DocumentHitRow>();
        DocumentCursor? after = null;
        while (true)
        {
            var page = await SearchAsync(ws, "deploy", after: after, take: 11);
            var items = page.Take(10).ToList();
            seen.AddRange(items);
            if (page.Count <= 10)
            {
                break;
            }

            var last = items[^1];
            after = new DocumentCursor(last.Score, (int)last.SourceType, last.Id);
        }

        Assert.Equal(25, seen.Count);
        Assert.Equal(25, seen.Select(h => h.Id).Distinct().Count());
        Assert.Equal((await SearchAsync(ws, "deploy")).Select(h => h.Id), seen.Select(h => h.Id));
    }

    [Fact]
    public async Task A_hit_carries_the_evidence_of_its_section()
    {
        var ws = await NewWorkspaceAsync(postgres, Ct);
        var repo = await NewRepositoryAsync(postgres, ws, Ct);
        await SaveDocumentAsync(postgres, ws, repo, "docs/auth.md", [Section(0, null, 0, string.Empty, "intro"), Section(1, 0, 1, "Login", "Users sign in.", 3, 9)], Ct);

        var hit = Assert.Single(await SearchAsync(ws, "login"));

        Assert.Equal("docs/auth.md", hit.Path);
        Assert.Equal(repo, hit.RepositoryId);
        Assert.Equal(1, hit.Version);
        Assert.Equal((3, 9), (hit.StartLine, hit.EndLine));
        Assert.NotNull(hit.SectionId);
    }
}
