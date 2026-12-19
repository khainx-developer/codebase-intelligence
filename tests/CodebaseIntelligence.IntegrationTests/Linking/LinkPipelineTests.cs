using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Connectors.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Documents;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Linking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Linking;

public sealed class LinkPipelineTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IDisposable
{
    private const string Doc =
        "Intro mentions PAY-10 at the root.\n"
        + "\n"
        + "# Orders\n"
        + "See `src/Orders/OrderService.cs` and PAY-9.\n"
        + "Also src/Orders/Closed.cs, src/Other/ElsewhereRepo.cs and src/Other/ElsewhereWorkspace.cs.\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ci-link-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private void WriteDoc(string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        File.WriteAllText(Path.Combine(_root, "docs", "a.md"), text);
    }

    private async Task<(WorkspaceId Workspace, RepositoryId Repository)> SeedAsync()
    {
        await using var db = postgres.CreateContext();
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var otherWorkspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repository = NewRepository(workspace.Id, "docs");
        var otherRepository = NewRepository(workspace.Id, "other");
        var foreignRepository = NewRepository(otherWorkspace.Id, "docs");
        db.AddRange(workspace, otherWorkspace, repository, otherRepository, foreignRepository);

        db.Files.AddRange(
            NewFile(workspace.Id, repository.Id, "src/Orders/OrderService.cs", null),
            NewFile(workspace.Id, repository.Id, "src/Orders/Closed.cs", 2),
            NewFile(workspace.Id, otherRepository.Id, "src/Other/ElsewhereRepo.cs", null),
            NewFile(otherWorkspace.Id, foreignRepository.Id, "src/Other/ElsewhereWorkspace.cs", null));
        await db.SaveChangesAsync(Ct);

        await new IssueStore(db, TimeProvider.System).SaveRunAsync(
            workspace.Id,
            "PAY",
            [new IssueSnapshot("PAY-9", "PAY", "Task", "Open", "s", "d", "u", DateTimeOffset.UtcNow, [], [], null, null, [])],
            DateTimeOffset.UtcNow,
            Ct);
        return (workspace.Id, repository.Id);
    }

    private static Repository NewRepository(WorkspaceId workspace, string name) =>
        new() { Id = RepositoryId.New(), WorkspaceId = workspace, Name = name, Location = "file:///" + name, CreatedAt = DateTimeOffset.UtcNow };

    private static SourceFile NewFile(WorkspaceId ws, RepositoryId repo, string path, int? validTo) =>
        new()
        {
            Id = FileId.For(repo, path, 1),
            WorkspaceId = ws,
            RepositoryId = repo,
            Path = path,
            ContentHash = "x",
            CommitSha = "abc",
            ValidFromVersion = 1,
            ValidToVersion = validTo,
        };

    private async Task RunAsync(WorkspaceId workspace, RepositoryId repository)
    {
        await using var db = postgres.CreateContext();
        var options = new DocumentOptions
        {
            Enabled = true,
            WorkspaceId = workspace.ToString(),
            RepositoryId = repository.ToString(),
            RepositoryRoot = _root,
            Paths = ["docs"],
        };
        var service = new DocumentIngestionService(
            new MarkdownFileScanner(),
            new DocumentStore(db),
            new ExplicitLinkService(new LinkStore(db)),
            Options.Create(options),
            NullLogger<DocumentIngestionService>.Instance);
        await service.IngestAsync(workspace, Ct);
    }

    private async Task<List<Relationship>> LinksAsync(WorkspaceId ws)
    {
        await using var db = postgres.CreateContext();
        return await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == ws && r.Origin == Origin.SourceLink)
            .OrderBy(r => r.Id)
            .ToListAsync(Ct);
    }

    /// <summary>Every column plus xmin: a rewritten row gets a new xmin even with identical values.</summary>
    private async Task<List<string>> RawRowsAsync(WorkspaceId ws, int documentVersion)
    {
        await using var db = postgres.CreateContext();
        return await db.Database.SqlQuery<string>(
            $"""
             SELECT r.xmin::text || ' ' || row_to_json(r)::text AS "Value"
             FROM relationships r
             WHERE r."WorkspaceId" = {ws.Value} AND (r."LinkEvidence" ->> 'DocumentVersion')::int = {documentVersion}
             ORDER BY r."Id"
             """).ToListAsync(Ct);
    }

    [Fact]
    public async Task Path_resolves_only_to_current_file_in_same_repo_and_workspace()
    {
        var (ws, repo) = await SeedAsync();
        WriteDoc(Doc);

        await RunAsync(ws, repo);

        var links = await LinksAsync(ws);
        var fileLink = Assert.Single(links, l => l.Type == RelationshipType.MentionsFile);
        Assert.Equal(EntityKind.Section, fileLink.SourceKind);
        Assert.Equal(EntityKind.File, fileLink.TargetKind);
        Assert.Equal(FileId.For(repo, "src/Orders/OrderService.cs", 1).Value, fileLink.TargetId);
        Assert.Equal(new LinkEvidence(repo.ToString(), EntityKind.Section, "docs/a.md", 1, null, 4, 4, null), fileLink.LinkEvidence);
        Assert.Equal(Origin.SourceLink, fileLink.Origin);
    }

    [Fact]
    public async Task Document_and_section_mentions_become_links_with_resolved_and_external_targets()
    {
        var (ws, repo) = await SeedAsync();
        WriteDoc(Doc);

        await RunAsync(ws, repo);

        var links = await LinksAsync(ws);
        Assert.Equal(3, links.Count);

        var root = Assert.Single(links, l => l.TargetExternalKey == "PAY-10");
        Assert.Equal(EntityKind.Document, root.SourceKind);
        Assert.Equal(DocumentId.For(ws, repo, "docs/a.md").Value, root.SourceId);
        Assert.Equal(1, root.LinkEvidence!.StartLine);
        Assert.Null(root.TargetId);

        var section = Assert.Single(links, l => l.Type == RelationshipType.MentionsIssue && l.TargetKind == EntityKind.Issue);
        Assert.Equal(EntityKind.Section, section.SourceKind);
        Assert.Equal(IssueId.For(ws, "PAY-9").Value, section.TargetId);
        Assert.Equal(4, section.LinkEvidence!.StartLine);
        Assert.Null(section.TargetExternalKey);
    }

    [Fact]
    public async Task Rerun_on_unchanged_documents_adds_no_rows_and_rewrites_none()
    {
        var (ws, repo) = await SeedAsync();
        WriteDoc(Doc);
        await RunAsync(ws, repo);
        var before = await RawRowsAsync(ws, 1);

        await RunAsync(ws, repo);

        // Three stated links and the one candidate that the same section produces.
        Assert.Equal(4, before.Count);
        Assert.Equal(before, await RawRowsAsync(ws, 1));
        Assert.Equal(3, (await LinksAsync(ws)).Count);
    }

    [Fact]
    public async Task Changed_document_keeps_old_rows_untouched_and_new_rows_carry_version_2()
    {
        var (ws, repo) = await SeedAsync();
        WriteDoc(Doc);
        await RunAsync(ws, repo);
        var versionOne = await RawRowsAsync(ws, 1);

        WriteDoc("New first line.\n" + Doc);
        await RunAsync(ws, repo);

        Assert.Equal(versionOne, await RawRowsAsync(ws, 1));
        var versionTwo = (await LinksAsync(ws)).Where(l => l.LinkEvidence!.DocumentVersion == 2).ToList();
        Assert.Equal(3, versionTwo.Count);
        Assert.Contains(versionTwo, l => l.TargetExternalKey == "PAY-10" && l.LinkEvidence!.StartLine == 2);
        Assert.Equal(6, (await LinksAsync(ws)).Count);
    }

    [Fact]
    public async Task Links_are_per_workspace_and_a_new_issue_resolves_the_external_link_in_place()
    {
        var (ws, repo) = await SeedAsync();
        WriteDoc(Doc);
        await RunAsync(ws, repo);
        var before = (await LinksAsync(ws)).Single(l => l.TargetExternalKey == "PAY-10");

        await using (var db = postgres.CreateContext())
        {
            await new IssueStore(db, TimeProvider.System).SaveRunAsync(
                ws,
                "PAY",
                [new IssueSnapshot("PAY-10", "PAY", "Task", "Open", "s", "d", "u", DateTimeOffset.UtcNow, [], [], null, null, [])],
                DateTimeOffset.UtcNow,
                Ct);
        }

        await RunAsync(ws, repo);

        var links = await LinksAsync(ws);
        Assert.Equal(3, links.Count);
        var after = Assert.Single(links, l => l.Id == before.Id);
        Assert.Equal(IssueId.For(ws, "PAY-10").Value, after.TargetId);
        Assert.Null(after.TargetExternalKey);
    }
}
