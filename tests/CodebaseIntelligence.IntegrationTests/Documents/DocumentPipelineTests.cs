using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Connectors.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Documents;
using CodebaseIntelligence.Infrastructure.Linking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Documents;

public sealed class DocumentPipelineTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IDisposable
{
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ci-pipeline-" + Guid.NewGuid().ToString("N"));

    private string Root => Path.Combine(_temp, "root");

    private string Docs => Path.Combine(Root, "docs");

    public void Dispose()
    {
        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private static string FixtureDocs => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Documents", "repo", "docs");

    private string FilePath(string relative) => Path.Combine(Docs, relative.Replace('/', Path.DirectorySeparatorChar));

    private void CopyFixture()
    {
        foreach (var source in Directory.EnumerateFiles(FixtureDocs, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(Docs, Path.GetRelativePath(FixtureDocs, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }
    }

    private async Task<(WorkspaceId Workspace, RepositoryId Repository)> SeedAsync()
    {
        await using var db = postgres.CreateContext();
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repository = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspace.Id,
            Name = "docs",
            Location = "file:///docs",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.AddRange(workspace, repository);
        await db.SaveChangesAsync(Ct);
        return (workspace.Id, repository.Id);
    }

    private async Task<DocumentIngestionResult> RunAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken? token = null)
    {
        await using var db = postgres.CreateContext();
        var options = new DocumentOptions
        {
            Enabled = true,
            WorkspaceId = workspace.ToString(),
            RepositoryId = repository.ToString(),
            RepositoryRoot = Root,
            Paths = ["docs"],
        };
        var service = new DocumentIngestionService(
            new MarkdownFileScanner(),
            new DocumentStore(db),
            new ExplicitLinkService(new LinkStore(db)),
            Options.Create(options),
            NullLogger<DocumentIngestionService>.Instance);
        return await service.IngestAsync(workspace, token ?? Ct);
    }

    /// <summary>
    /// Every column of every document and section row, plus xmin: a row rewritten with identical values still gets
    /// a new xmin, so equality proves the row was not touched.
    /// </summary>
    private async Task<List<string>> RowsAsync(WorkspaceId workspace, string pathPattern = "%")
    {
        await using var db = postgres.CreateContext();
        var documents = await db.Database.SqlQuery<string>(
            $"""
             SELECT 'doc ' || d.xmin::text || ' ' || row_to_json(d)::text AS "Value"
             FROM documents d
             WHERE d."WorkspaceId" = {workspace.Value} AND d."SourcePath" LIKE {pathPattern}
             ORDER BY d."Id"
             """).ToListAsync(Ct);
        var sections = await db.Database.SqlQuery<string>(
            $"""
             SELECT 'sec ' || s.xmin::text || ' ' || row_to_json(s)::text AS "Value"
             FROM sections s
             WHERE s."WorkspaceId" = {workspace.Value} AND s."SourcePath" LIKE {pathPattern}
             ORDER BY s."Id"
             """).ToListAsync(Ct);
        return [.. documents, .. sections];
    }

    private async Task<List<Document>> DocumentsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return await db.Documents.AsNoTracking().Where(d => d.WorkspaceId == workspace).OrderBy(d => d.SourcePath).ToListAsync(Ct);
    }

    private async Task<List<Section>> SectionsAsync(WorkspaceId workspace, string? path = null)
    {
        await using var db = postgres.CreateContext();
        return await db.Sections.AsNoTracking()
            .Where(s => s.WorkspaceId == workspace && (path == null || s.SourcePath == path))
            .OrderBy(s => s.SourcePath).ThenBy(s => s.Ordinal)
            .ToListAsync(Ct);
    }

    [Fact]
    public async Task Run_over_three_files_stores_three_documents_and_one_section_per_heading()
    {
        CopyFixture();
        // A .txt file next to the fixtures must be ignored.
        File.WriteAllText(FilePath("notes.txt"), "# not markdown");
        var (ws, repo) = await SeedAsync();

        var result = await RunAsync(ws, repo);

        // Heading lines are counted from the fixture files themselves. readme.md also has text before its first
        // heading, so the splitter emits one extra root section (Level 0) for it, counted separately.
        var headingLines = Directory.EnumerateFiles(Docs, "*.md", SearchOption.AllDirectories)
            .SelectMany(File.ReadAllLines)
            .Count(line => line.StartsWith('#'));
        Assert.Equal(5, headingLines);

        var documents = await DocumentsAsync(ws);
        Assert.Equal(["docs/guide.md", "docs/notes/faq.md", "docs/readme.md"], documents.Select(d => d.SourcePath));
        Assert.All(documents, d =>
        {
            Assert.Equal(ws, d.WorkspaceId);
            Assert.Equal(repo, d.RepositoryId);
        });

        var sections = await SectionsAsync(ws);
        Assert.All(sections, s => Assert.Equal(ws, s.WorkspaceId));
        Assert.Equal(headingLines, sections.Count(s => s.Level > 0));
        var root = Assert.Single(sections, s => s.Level == 0);
        Assert.Equal("docs/readme.md", root.SourcePath);
        Assert.Equal("", root.Title);
        Assert.Equal(headingLines + 1, sections.Count);
        Assert.Equal(new DocumentIngestionResult(Documents: 3, Sections: headingLines + 1, SkippedFiles: 0), result);
    }

    [Fact]
    public async Task Second_run_over_unchanged_files_leaves_rows_unchanged()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var rowsBefore = await RowsAsync(ws);
        Assert.Equal(3 + 6, rowsBefore.Count);

        await RunAsync(ws, repo);

        Assert.Equal(rowsBefore, await RowsAsync(ws));
    }

    [Fact]
    public async Task Editing_one_file_bumps_only_that_documents_version()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var before = (await DocumentsAsync(ws)).ToDictionary(d => d.SourcePath);
        var readmeRows = await RowsAsync(ws, "docs/readme.md");
        var faqRows = await RowsAsync(ws, "docs/notes/faq.md");

        File.AppendAllText(FilePath("guide.md"), "\n## Extra\n\nAdded after the first run.\n");
        await RunAsync(ws, repo);

        var after = (await DocumentsAsync(ws)).ToDictionary(d => d.SourcePath);
        Assert.Equal(3, after.Count);
        Assert.Equal(2, after["docs/guide.md"].Version);
        Assert.NotEqual(before["docs/guide.md"].ContentHash, after["docs/guide.md"].ContentHash);
        Assert.Equal(1, after["docs/readme.md"].Version);
        Assert.Equal(1, after["docs/notes/faq.md"].Version);
        Assert.Equal(readmeRows, await RowsAsync(ws, "docs/readme.md"));
        Assert.Equal(faqRows, await RowsAsync(ws, "docs/notes/faq.md"));

        var guideSections = await SectionsAsync(ws, "docs/guide.md");
        Assert.Equal(["Guide", "Setup", "Extra"], guideSections.Select(s => s.Title));
        Assert.All(guideSections, s =>
        {
            Assert.Equal(2, s.Version);
            Assert.Equal(after["docs/guide.md"].ContentHash, s.ContentHash);
        });
    }

    [Fact]
    public async Task Empty_and_headingless_files_store_without_error()
    {
        Directory.CreateDirectory(Docs);
        File.WriteAllBytes(FilePath("empty.md"), []);
        File.WriteAllText(FilePath("plain.md"), "Just prose, no headings.\n");
        File.WriteAllText(FilePath("preamble.md"), "Intro text.\n\n# Heading\n\nBody.\n");
        var (ws, repo) = await SeedAsync();

        var result = await RunAsync(ws, repo);

        var documents = (await DocumentsAsync(ws)).ToDictionary(d => d.SourcePath);
        Assert.Equal(["docs/empty.md", "docs/plain.md", "docs/preamble.md"], documents.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(EmptySha256, documents["docs/empty.md"].ContentHash);
        Assert.Empty(await SectionsAsync(ws, "docs/empty.md"));

        var plain = Assert.Single(await SectionsAsync(ws, "docs/plain.md"));
        Assert.Equal(0, plain.Level);
        Assert.Null(plain.ParentOrdinal);
        Assert.Equal("Just prose, no headings.", plain.Text);

        var preamble = await SectionsAsync(ws, "docs/preamble.md");
        Assert.Equal([0, 1], preamble.Select(s => s.Level));
        Assert.Equal(["", "Heading"], preamble.Select(s => s.Title));
        Assert.Equal(0, preamble[1].ParentOrdinal);
        Assert.Equal(new DocumentIngestionResult(Documents: 3, Sections: 3, SkippedFiles: 0), result);
    }

    [Fact]
    public async Task Locked_file_fails_the_run_and_persists_nothing()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var rowsBefore = await RowsAsync(ws);

        File.AppendAllText(FilePath("guide.md"), "\n## Edited\n\nChanged after the first run.\n");
        await using (new FileStream(FilePath("notes/faq.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => RunAsync(ws, repo));
        }

        Assert.Equal(rowsBefore, await RowsAsync(ws));
        var documents = await DocumentsAsync(ws);
        Assert.Equal(3, documents.Count);
        Assert.All(documents, d =>
        {
            Assert.True(d.IsActive);
            Assert.Equal(1, d.Version);
        });
    }

    [Fact]
    public async Task Cancelled_token_fails_before_any_database_work()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(ws, repo, cts.Token));

        Assert.Empty(await DocumentsAsync(ws));
        Assert.Empty(await SectionsAsync(ws));
    }

    [Fact]
    public async Task Removed_file_is_marked_inactive_and_reactivated_with_the_version_rule()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var guideRows = await RowsAsync(ws, "docs/guide.md");
        var readmeRows = await RowsAsync(ws, "docs/readme.md");
        var faqBefore = (await DocumentsAsync(ws)).Single(d => d.SourcePath == "docs/notes/faq.md");
        var faqSectionRowsBefore = (await RowsAsync(ws, "docs/notes/faq.md")).Where(r => r.StartsWith("sec ", StringComparison.Ordinal)).ToList();
        var faqContent = File.ReadAllBytes(FilePath("notes/faq.md"));
        var countBefore = (await DocumentsAsync(ws)).Count + (await SectionsAsync(ws)).Count;

        File.Delete(FilePath("notes/faq.md"));
        await RunAsync(ws, repo);

        var inactive = (await DocumentsAsync(ws)).Single(d => d.SourcePath == "docs/notes/faq.md");
        Assert.False(inactive.IsActive);
        Assert.Equal(faqBefore.Version, inactive.Version);
        Assert.Equal(faqBefore.ContentHash, inactive.ContentHash);
        Assert.Equal(faqBefore.Id, inactive.Id);
        Assert.Equal(countBefore, (await DocumentsAsync(ws)).Count + (await SectionsAsync(ws)).Count);
        Assert.Equal(
            faqSectionRowsBefore,
            (await RowsAsync(ws, "docs/notes/faq.md")).Where(r => r.StartsWith("sec ", StringComparison.Ordinal)).ToList());
        Assert.Equal(guideRows, await RowsAsync(ws, "docs/guide.md"));
        Assert.Equal(readmeRows, await RowsAsync(ws, "docs/readme.md"));

        File.WriteAllBytes(FilePath("notes/faq.md"), faqContent);
        await RunAsync(ws, repo);

        var reactivated = (await DocumentsAsync(ws)).Single(d => d.SourcePath == "docs/notes/faq.md");
        Assert.True(reactivated.IsActive);
        Assert.Equal(faqBefore.Version, reactivated.Version);
        Assert.Equal(faqBefore.ContentHash, reactivated.ContentHash);
        Assert.Equal(
            faqSectionRowsBefore,
            (await RowsAsync(ws, "docs/notes/faq.md")).Where(r => r.StartsWith("sec ", StringComparison.Ordinal)).ToList());
    }

    [Fact]
    public async Task Zero_files_with_active_documents_fails_and_changes_nothing()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var rowsBefore = await RowsAsync(ws);
        Assert.Equal(3 + 6, rowsBefore.Count);

        foreach (var file in Directory.EnumerateFiles(Docs, "*.md", SearchOption.AllDirectories).ToList())
        {
            File.Delete(file);
        }

        var exception = await Assert.ThrowsAsync<DocumentIngestionException>(() => RunAsync(ws, repo));

        Assert.Contains("active documents", exception.Message, StringComparison.Ordinal);
        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.All(await DocumentsAsync(ws), d => Assert.True(d.IsActive));
    }

    [Fact]
    public async Task Zero_files_with_no_active_documents_succeeds_with_no_rows()
    {
        Directory.CreateDirectory(Docs);
        var (ws, repo) = await SeedAsync();

        var result = await RunAsync(ws, repo);

        Assert.Equal(new DocumentIngestionResult(Documents: 0, Sections: 0, SkippedFiles: 0), result);
        Assert.Empty(await DocumentsAsync(ws));
        Assert.Empty(await SectionsAsync(ws));
    }

    [Fact]
    public async Task Missing_root_with_active_documents_fails_and_changes_nothing()
    {
        CopyFixture();
        var (ws, repo) = await SeedAsync();
        await RunAsync(ws, repo);
        var rowsBefore = await RowsAsync(ws);

        Directory.Delete(Root, recursive: true);

        var exception = await Assert.ThrowsAsync<DocumentIngestionException>(() => RunAsync(ws, repo));

        Assert.Contains("active documents", exception.Message, StringComparison.Ordinal);
        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.All(await DocumentsAsync(ws), d => Assert.True(d.IsActive));
    }

    [Fact]
    public async Task Missing_root_with_no_active_documents_succeeds()
    {
        var (ws, repo) = await SeedAsync();
        Assert.False(Directory.Exists(Root));

        var result = await RunAsync(ws, repo);

        Assert.Equal(new DocumentIngestionResult(Documents: 0, Sections: 0, SkippedFiles: 0), result);
        Assert.Empty(await DocumentsAsync(ws));
        Assert.Empty(await SectionsAsync(ws));
    }
}
