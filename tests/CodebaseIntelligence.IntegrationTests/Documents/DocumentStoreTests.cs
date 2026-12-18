using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Documents;

public sealed partial class DocumentStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex LowercaseSha256();

    private static string HashOf(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static DocumentSnapshot Doc(string path, string hash, params string[] titles) =>
        new(path, hash, titles.Select((title, i) =>
            new SectionSnapshot(i, i == 0 ? null : 0, i == 0 ? 1 : 2, title, "body of " + title, i * 4 + 1, i * 4 + 4)).ToList());

    private static HashSet<string> Seen(params string[] paths) => new HashSet<string>(paths, StringComparer.Ordinal);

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

    private async Task SaveAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<DocumentSnapshot> documents,
        IReadOnlySet<string>? seen = null,
        CancellationToken? token = null,
        bool foundAnyFile = true)
    {
        await using var db = postgres.CreateContext();
        await new DocumentStore(db).SaveRunAsync(
            workspace,
            repository,
            documents,
            seen ?? Seen([.. documents.Select(d => d.SourcePath)]),
            foundAnyFile,
            token ?? Ct);
    }

    /// <summary>
    /// Every column of every document and section row, plus xmin: a row that was rewritten with identical values
    /// still gets a new xmin, so equality proves the row was not touched at all.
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

    private async Task<Document> LoadDocumentAsync(WorkspaceId workspace, RepositoryId repository, string path)
    {
        await using var db = postgres.CreateContext();
        return await db.Documents.AsNoTracking()
            .SingleAsync(d => d.WorkspaceId == workspace && d.RepositoryId == repository && d.SourcePath == path, Ct);
    }

    private async Task<List<Section>> LoadSectionsAsync(WorkspaceId workspace, string path)
    {
        await using var db = postgres.CreateContext();
        return await db.Sections.AsNoTracking()
            .Where(s => s.WorkspaceId == workspace && s.SourcePath == path)
            .OrderBy(s => s.Ordinal)
            .ToListAsync(Ct);
    }

    private async Task<(int Documents, int Sections)> CountsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return (
            await db.Documents.CountAsync(d => d.WorkspaceId == workspace, Ct),
            await db.Sections.CountAsync(s => s.WorkspaceId == workspace, Ct));
    }

    [Fact]
    public async Task Stored_rows_carry_repository_path_hash_and_version()
    {
        var (ws, repo) = await SeedAsync();
        var path = "docs/guide/a.md";
        var hash = HashOf("a");

        await SaveAsync(ws, repo, [Doc(path, hash, "Intro", "Setup", "Usage")]);

        var document = await LoadDocumentAsync(ws, repo, path);
        Assert.NotEqual(Guid.Empty, document.RepositoryId.Value);
        Assert.Equal(repo, document.RepositoryId);
        Assert.Equal(DocumentId.For(ws, repo, path), document.Id);
        Assert.DoesNotContain('\\', document.SourcePath);
        Assert.DoesNotContain(':', document.SourcePath);
        Assert.False(document.SourcePath.StartsWith('/'));
        Assert.Matches(LowercaseSha256(), document.ContentHash);
        Assert.Equal(hash, document.ContentHash);
        Assert.Equal(1, document.Version);
        Assert.True(document.IsActive);
        Assert.Equal(Origin.SourceSystem, document.Origin);

        var sections = await LoadSectionsAsync(ws, path);
        Assert.Equal(3, sections.Count);
        Assert.Equal([0, 1, 2], sections.Select(s => s.Ordinal));
        Assert.Equal(["Intro", "Setup", "Usage"], sections.Select(s => s.Title));
        Assert.Equal([null, 0, 0], sections.Select(s => s.ParentOrdinal));
        Assert.Equal(["body of Intro", "body of Setup", "body of Usage"], sections.Select(s => s.Text));
        Assert.Equal([1, 5, 9], sections.Select(s => s.StartLine));
        Assert.Equal([4, 8, 12], sections.Select(s => s.EndLine));
        foreach (var section in sections)
        {
            Assert.Equal(SectionId.For(document.Id, section.Ordinal), section.Id);
            Assert.Equal(document.Id, section.DocumentId);
            Assert.Equal(document.RepositoryId, section.RepositoryId);
            Assert.Equal(document.SourcePath, section.SourcePath);
            Assert.Equal(document.ContentHash, section.ContentHash);
            Assert.Equal(document.Version, section.Version);
            Assert.Equal(Origin.SourceSystem, section.Origin);
        }
    }

    [Fact]
    public async Task Unchanged_snapshot_writes_nothing()
    {
        var (ws, repo) = await SeedAsync();
        DocumentSnapshot[] run = [Doc("docs/a.md", HashOf("a"), "A", "A1"), Doc("docs/b.md", HashOf("b"), "B")];

        await SaveAsync(ws, repo, run);
        var rowsBefore = await RowsAsync(ws);
        var countsBefore = await CountsAsync(ws);

        await SaveAsync(ws, repo, run);

        Assert.Equal((2, 3), countsBefore);
        Assert.Equal(countsBefore, await CountsAsync(ws));
        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.Equal(1, (await LoadDocumentAsync(ws, repo, "docs/a.md")).Version);
        Assert.Equal(1, (await LoadDocumentAsync(ws, repo, "docs/b.md")).Version);
    }

    [Fact]
    public async Task Edited_document_changes_only_itself()
    {
        var (ws, repo) = await SeedAsync();
        var a = Doc("docs/a.md", HashOf("a"), "A", "A1", "A2");
        var b = Doc("docs/b.md", HashOf("b"), "B", "B1", "B2");
        var c = Doc("docs/c.md", HashOf("c"), "C", "C1", "C2");
        await SaveAsync(ws, repo, [a, b, c]);

        var aBefore = await RowsAsync(ws, "docs/a.md");
        var cBefore = await RowsAsync(ws, "docs/c.md");
        var oldBSections = await LoadSectionsAsync(ws, "docs/b.md");
        var editedHash = HashOf("b edited");

        await SaveAsync(ws, repo, [a, Doc("docs/b.md", editedHash, "New", "Newer"), c]);

        var document = await LoadDocumentAsync(ws, repo, "docs/b.md");
        Assert.Equal(2, document.Version);
        Assert.Equal(editedHash, document.ContentHash);
        Assert.True(document.IsActive);

        var sections = await LoadSectionsAsync(ws, "docs/b.md");
        Assert.Equal([0, 1], sections.Select(s => s.Ordinal));
        Assert.Equal(["New", "Newer"], sections.Select(s => s.Title));
        Assert.Equal(["body of New", "body of Newer"], sections.Select(s => s.Text));
        Assert.All(sections, s =>
        {
            Assert.Equal(2, s.Version);
            Assert.Equal(editedHash, s.ContentHash);
        });
        Assert.Equal(3, oldBSections.Count);
        Assert.DoesNotContain(sections, s => s.Id == oldBSections[2].Id);

        Assert.Equal(aBefore, await RowsAsync(ws, "docs/a.md"));
        Assert.Equal(cBefore, await RowsAsync(ws, "docs/c.md"));
        Assert.Equal((3, 8), await CountsAsync(ws));
    }

    [Fact]
    public async Task Same_path_in_two_workspaces_is_isolated()
    {
        var (wsA, repoA) = await SeedAsync();
        var (wsB, repoB) = await SeedAsync();
        var path = "docs/shared.md";

        await SaveAsync(wsA, repoA, [Doc(path, HashOf("same"), "One", "Two")]);
        await SaveAsync(wsB, repoB, [Doc(path, HashOf("same"), "One", "Two")]);

        var docA = await LoadDocumentAsync(wsA, repoA, path);
        var docB = await LoadDocumentAsync(wsB, repoB, path);
        Assert.NotEqual(docA.Id, docB.Id);
        var sectionsA = await LoadSectionsAsync(wsA, path);
        var sectionsB = await LoadSectionsAsync(wsB, path);
        Assert.Equal(2, sectionsA.Count);
        Assert.Equal(2, sectionsB.Count);
        Assert.Empty(sectionsA.Select(s => s.Id).Intersect(sectionsB.Select(s => s.Id)));

        var rowsA = await RowsAsync(wsA);

        await SaveAsync(wsB, repoB, [Doc(path, HashOf("edited"), "Only")]);

        Assert.Equal(2, (await LoadDocumentAsync(wsB, repoB, path)).Version);
        Assert.Equal(rowsA, await RowsAsync(wsA));

        await using (var db = postgres.CreateContext())
        {
            var onlyA = await db.Documents.Where(d => d.WorkspaceId == wsA).ToListAsync(Ct);
            var onlyASections = await db.Sections.Where(s => s.WorkspaceId == wsA).ToListAsync(Ct);
            Assert.Equal([docA.Id], onlyA.Select(d => d.Id));
            Assert.Equal(2, onlyASections.Count);
            Assert.All(onlyASections, s => Assert.Equal(docA.Id, s.DocumentId));
        }

        await SaveAsync(wsB, repoB, [], Seen());

        Assert.False((await LoadDocumentAsync(wsB, repoB, path)).IsActive);
        Assert.True((await LoadDocumentAsync(wsA, repoA, path)).IsActive);
        Assert.Equal(rowsA, await RowsAsync(wsA));
    }

    [Fact]
    public async Task Failed_run_persists_nothing_including_isactive_changes()
    {
        var (ws, repo) = await SeedAsync();
        var a = Doc("docs/a.md", HashOf("a"), "A", "A1");
        var c = Doc("docs/c.md", HashOf("c"), "C");
        await SaveAsync(ws, repo, [a, c]);
        var rowsBefore = await RowsAsync(ws);

        var failing = new DocumentSnapshot("docs/b.md", new string('f', 65), [new SectionSnapshot(0, null, 1, "B", "x", 1, 1)]);
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(
            ws,
            repo,
            [Doc("docs/a.md", HashOf("a edited"), "A new", "A new 2", "A new 3"), failing],
            Seen("docs/a.md", "docs/b.md")));

        var documentA = await LoadDocumentAsync(ws, repo, "docs/a.md");
        Assert.Equal(HashOf("a"), documentA.ContentHash);
        Assert.Equal(1, documentA.Version);
        Assert.Equal(["A", "A1"], (await LoadSectionsAsync(ws, "docs/a.md")).Select(s => s.Title));
        Assert.True((await LoadDocumentAsync(ws, repo, "docs/c.md")).IsActive);

        await using (var db = postgres.CreateContext())
        {
            Assert.False(await db.Documents.AnyAsync(d => d.WorkspaceId == ws && d.SourcePath == "docs/b.md", Ct));
        }

        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.Equal((2, 3), await CountsAsync(ws));
    }

    [Fact]
    public async Task Cancelled_token_persists_nothing()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, repo, [Doc("docs/a.md", HashOf("a"), "A"), Doc("docs/b.md", HashOf("b"), "B")]);
        var rowsBefore = await RowsAsync(ws);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SaveAsync(
            ws,
            repo,
            [Doc("docs/a.md", HashOf("a edited"), "A new", "A new 2"), Doc("docs/new.md", HashOf("new"), "N")],
            Seen("docs/a.md", "docs/new.md"),
            cts.Token));

        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.Equal((2, 2), await CountsAsync(ws));
        Assert.True((await LoadDocumentAsync(ws, repo, "docs/b.md")).IsActive);
    }

    [Fact]
    public async Task Repository_of_another_workspace_is_rejected()
    {
        var (wsA, repoA) = await SeedAsync();
        var (wsB, _) = await SeedAsync();
        await SaveAsync(wsA, repoA, [Doc("docs/a.md", HashOf("a"), "A")]);
        var rowsA = await RowsAsync(wsA);

        await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(
            wsB,
            repoA,
            [Doc("docs/a.md", HashOf("a"), "A"), Doc("docs/x.md", HashOf("x"), "X")]));

        Assert.Equal((0, 0), await CountsAsync(wsB));
        Assert.Equal(rowsA, await RowsAsync(wsA));
        Assert.Equal((1, 1), await CountsAsync(wsA));
    }

    [Fact]
    public async Task Reactivated_document_with_changed_hash_gets_version_plus_one()
    {
        var (ws, repo) = await SeedAsync();
        var path = "docs/a.md";
        await SaveAsync(ws, repo, [Doc(path, HashOf("a"), "A", "A1", "A2")]);
        await SaveAsync(ws, repo, [], Seen());

        var inactive = await LoadDocumentAsync(ws, repo, path);
        Assert.False(inactive.IsActive);
        Assert.Equal(1, inactive.Version);

        var newHash = HashOf("a back, different");
        await SaveAsync(ws, repo, [Doc(path, newHash, "Back", "Again")]);

        var document = await LoadDocumentAsync(ws, repo, path);
        Assert.True(document.IsActive);
        Assert.Equal(2, document.Version);
        Assert.Equal(newHash, document.ContentHash);

        var sections = await LoadSectionsAsync(ws, path);
        Assert.Equal(["Back", "Again"], sections.Select(s => s.Title));
        Assert.All(sections, s =>
        {
            Assert.Equal(2, s.Version);
            Assert.Equal(newHash, s.ContentHash);
        });
    }

    [Fact]
    public async Task Inactive_document_sections_are_never_touched()
    {
        var (ws, repo) = await SeedAsync();
        var a = Doc("docs/a.md", HashOf("a"), "A", "A1");
        var b = Doc("docs/b.md", HashOf("b"), "B");
        await SaveAsync(ws, repo, [a, b]);
        var sectionsBefore = (await RowsAsync(ws, "docs/a.md")).Where(r => r.StartsWith("sec ", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, sectionsBefore.Count);

        await SaveAsync(ws, repo, [b]);

        var document = await LoadDocumentAsync(ws, repo, "docs/a.md");
        Assert.False(document.IsActive);
        Assert.Equal(1, document.Version);
        Assert.Equal(HashOf("a"), document.ContentHash);
        var sectionsAfter = (await RowsAsync(ws, "docs/a.md")).Where(r => r.StartsWith("sec ", StringComparison.Ordinal)).ToList();
        Assert.Equal(sectionsBefore, sectionsAfter);
        Assert.Equal((2, 3), await CountsAsync(ws));
    }

    [Fact]
    public async Task Already_inactive_document_run_is_a_no_op()
    {
        var (ws, repo) = await SeedAsync();
        var a = Doc("docs/a.md", HashOf("a"), "A", "A1");
        var b = Doc("docs/b.md", HashOf("b"), "B");
        await SaveAsync(ws, repo, [a, b]);
        await SaveAsync(ws, repo, [b]);
        Assert.False((await LoadDocumentAsync(ws, repo, "docs/a.md")).IsActive);
        var rowsBefore = await RowsAsync(ws);
        var countsBefore = await CountsAsync(ws);

        await SaveAsync(ws, repo, [b]);

        Assert.Equal(countsBefore, await CountsAsync(ws));
        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.False((await LoadDocumentAsync(ws, repo, "docs/a.md")).IsActive);
    }

    [Fact]
    public async Task Not_found_any_file_with_active_documents_throws_and_changes_nothing()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, repo, [Doc("docs/a.md", HashOf("a"), "A", "A1"), Doc("docs/b.md", HashOf("b"), "B")]);
        var rowsBefore = await RowsAsync(ws);

        var exception = await Assert.ThrowsAsync<DocumentIngestionException>(() =>
            SaveAsync(ws, repo, [], Seen(), foundAnyFile: false));

        Assert.Contains("active documents", exception.Message, StringComparison.Ordinal);
        Assert.Equal((2, 3), await CountsAsync(ws));
        Assert.Equal(rowsBefore, await RowsAsync(ws));
    }

    [Fact]
    public async Task Not_found_any_file_with_only_inactive_documents_succeeds_without_changes()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, repo, [Doc("docs/a.md", HashOf("a"), "A", "A1")]);
        await SaveAsync(ws, repo, [], Seen());
        Assert.False((await LoadDocumentAsync(ws, repo, "docs/a.md")).IsActive);
        var rowsBefore = await RowsAsync(ws);

        await SaveAsync(ws, repo, [], Seen(), foundAnyFile: false);

        Assert.Equal(rowsBefore, await RowsAsync(ws));
        Assert.Equal((1, 2), await CountsAsync(ws));
    }

    [Fact]
    public async Task Found_files_with_no_snapshots_still_deactivates_documents_not_seen()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, repo, [Doc("docs/a.md", HashOf("a"), "A"), Doc("docs/b.md", HashOf("b"), "B")]);

        await SaveAsync(ws, repo, [], Seen("docs/b.md"), foundAnyFile: true);

        Assert.False((await LoadDocumentAsync(ws, repo, "docs/a.md")).IsActive);
        Assert.True((await LoadDocumentAsync(ws, repo, "docs/b.md")).IsActive);
        Assert.Equal((2, 2), await CountsAsync(ws));
    }
}
