using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodebaseIntelligence.IntegrationTests.Linking;

public sealed class LinkStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LinkRecord CommitLink(RepositoryId repository, string sha = "abc123", string key = "PAY-1", Guid? targetId = null, EntityKind? targetKind = null)
    {
        var repo = repository.ToString();
        return new LinkRecord(
            repository,
            EntityKind.Commit,
            LinkSourceIds.ForCommit(repo, sha),
            null,
            RelationshipType.MentionsIssue,
            key,
            targetKind,
            targetId,
            new LinkEvidence(repo, EntityKind.Commit, sha, null, sha, 1, 1, key));
    }

    private static LinkRecord SectionLink(WorkspaceId ws, RepositoryId repository, string key, int version, int line)
    {
        var doc = DocumentId.For(ws, repository, "docs/a.md");
        var section = SectionId.For(doc, 1);
        return new LinkRecord(
            repository,
            EntityKind.Section,
            section.Value,
            version,
            RelationshipType.MentionsIssue,
            key,
            null,
            null,
            new LinkEvidence(repository.ToString(), EntityKind.Section, "docs/a.md", version, null, line, line, key));
    }

    private async Task<(WorkspaceId Workspace, RepositoryId Repository)> SeedAsync(WorkspaceId? workspace = null)
    {
        await using var db = postgres.CreateContext();
        var ws = workspace ?? WorkspaceId.New();
        if (workspace is null)
        {
            db.Add(new Workspace { Id = ws, Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow });
        }

        var repository = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws,
            Name = "repo-" + Guid.NewGuid().ToString("N"),
            Location = "file:///repo",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(repository);
        await db.SaveChangesAsync(Ct);
        return (ws, repository.Id);
    }

    private async Task<int> SaveAsync(WorkspaceId ws, params LinkRecord[] links)
    {
        await using var db = postgres.CreateContext();
        return await new LinkStore(db).SaveLinksAsync(ws, links, Ct);
    }

    private async Task<List<Relationship>> RowsAsync(WorkspaceId ws)
    {
        await using var db = postgres.CreateContext();
        return await db.Relationships.AsNoTracking().Where(r => r.WorkspaceId == ws).OrderBy(r => r.Id).ToListAsync(Ct);
    }

    [Fact]
    public async Task Saved_commit_link_has_SourceLink_origin_and_evidence_json()
    {
        var (ws, repo) = await SeedAsync();
        var link = CommitLink(repo);

        Assert.Equal(1, await SaveAsync(ws, link));

        var row = Assert.Single(await RowsAsync(ws));
        Assert.Equal(RelationshipId.ForLink(ws, EntityKind.Commit, link.SourceId, null, RelationshipType.MentionsIssue, "PAY-1"), row.Id);
        Assert.Equal(Origin.SourceLink, row.Origin);
        Assert.Equal(Confidence.High, row.Confidence);
        Assert.Equal("explicit-link/v1", row.ExtractionMethod);
        Assert.Equal("linker/1", row.AnalyzerVersion);
        Assert.Equal(0, row.ValidFromVersion);
        Assert.Null(row.ValidToVersion);
        Assert.Equal(repo, row.RepositoryId);
        Assert.Equal(link.Evidence, row.LinkEvidence);
        Assert.Equal(new SourceEvidence(null, "link:commit:abc123", 1, 1), row.Evidence);
        Assert.Null(row.TargetKind);
        Assert.Null(row.TargetId);
        Assert.Equal("PAY-1", row.TargetExternalKey);

        await using var db = postgres.CreateContext();
        var json = await db.Database
            .SqlQueryRaw<string>("SELECT \"LinkEvidence\"::text AS \"Value\" FROM relationships WHERE \"Id\" = {0}", row.Id.Value)
            .SingleAsync(Ct);
        Assert.Contains("\"Repository\"", json, StringComparison.Ordinal);
        Assert.Contains("\"JiraKey\"", json, StringComparison.Ordinal);
        Assert.Contains("abc123", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saved_branch_link_persists_branch_evidence()
    {
        var (ws, repo) = await SeedAsync();
        var evidence = new LinkEvidence(repo.ToString(), EntityKind.Branch, "feature/PAY-456-refund", null, null, 1, 1, "PAY-456");
        var link = new LinkRecord(
            repo,
            EntityKind.Branch,
            LinkSourceIds.ForBranch(repo.ToString(), "feature/PAY-456-refund"),
            null,
            RelationshipType.MentionsIssue,
            "PAY-456",
            null,
            null,
            evidence);

        await SaveAsync(ws, link);

        var row = Assert.Single(await RowsAsync(ws));
        Assert.Equal(EntityKind.Branch, row.SourceKind);
        Assert.Equal(evidence, row.LinkEvidence);
        Assert.Equal("link:branch:feature/PAY-456-refund", row.Evidence.CommitSha);
    }

    [Fact]
    public async Task Save_with_invalid_evidence_throws_and_writes_no_rows()
    {
        var (ws, repo) = await SeedAsync();
        var good = CommitLink(repo);
        var bad = CommitLink(repo, sha: "def456", key: "PAY-2") with
        {
            Evidence = new LinkEvidence(repo.ToString(), EntityKind.Commit, "", null, "def456", 1, 1, "PAY-2"),
        };

        await Assert.ThrowsAsync<ArgumentException>(() => SaveAsync(ws, good, bad));

        Assert.Empty(await RowsAsync(ws));
    }

    [Fact]
    public async Task Save_for_a_repository_of_another_workspace_throws_and_writes_no_rows()
    {
        var (wsA, repoA) = await SeedAsync();
        var (wsB, _) = await SeedAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(wsB, CommitLink(repoA)));

        Assert.Empty(await RowsAsync(wsA));
        Assert.Empty(await RowsAsync(wsB));
    }

    [Fact]
    public async Task Raw_insert_SourceLink_without_LinkEvidence_violates_check_constraint()
    {
        var (ws, repo) = await SeedAsync();
        await using var db = postgres.CreateContext();

        var insert = db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO relationships ("Id","WorkspaceId","RepositoryId","SourceKind","SourceId","Type","TargetExternalKey","Origin","Confidence",
                "ExtractionMethod","AnalyzerVersion","ValidFromVersion","Evidence_CommitSha","Evidence_StartLine","Evidence_EndLine")
            VALUES ({0},{1},{2},'Commit',{3},'MentionsIssue','PAY-1','SourceLink','High','m','v',0,'link:commit:x',1,1)
            """,
            [Guid.NewGuid(), ws.Value, repo.Value, Guid.NewGuid()],
            Ct);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => insert);
        Assert.Equal("ck_relationships_link_evidence", ex.ConstraintName);
    }

    [Fact]
    public async Task Query_by_SourceLink_and_new_types_returns_rows_and_none_AiInferred()
    {
        var (ws, repo) = await SeedAsync();
        var fileId = Guid.NewGuid();
        var file = CommitLink(repo, key: "PAY-1");
        var mentionsFile = SectionLink(ws, repo, "src/a.cs", 1, 3) with
        {
            Type = RelationshipType.MentionsFile,
            TargetKind = EntityKind.File,
            TargetId = fileId,
        };
        await SaveAsync(ws, file, mentionsFile);

        await using var db = postgres.CreateContext();
        var rows = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == ws && r.Origin == Origin.SourceLink
                        && (r.Type == RelationshipType.MentionsIssue || r.Type == RelationshipType.MentionsFile))
            .ToListAsync(Ct);

        Assert.Equal(2, rows.Count);
        Assert.False(await db.Relationships.AnyAsync(
            r => r.WorkspaceId == ws
                 && (r.Type == RelationshipType.MentionsIssue || r.Type == RelationshipType.MentionsFile)
                 && r.Origin == Origin.AiInferred,
            Ct));
        var fileRow = rows.Single(r => r.Type == RelationshipType.MentionsFile);
        Assert.Equal(EntityKind.File, fileRow.TargetKind);
        Assert.Equal(fileId, fileRow.TargetId);
        Assert.Null(fileRow.TargetExternalKey);
    }

    [Fact]
    public async Task Unknown_issue_stores_external_key_then_resolves_in_place_on_rerun()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, CommitLink(repo, key: "PAY-9"));
        var before = Assert.Single(await RowsAsync(ws));
        Assert.Equal("PAY-9", before.TargetExternalKey);
        Assert.Null(before.TargetId);

        await using (var db = postgres.CreateContext())
        {
            await new IssueStore(db, TimeProvider.System).SaveRunAsync(
                ws,
                "PAY",
                [new IssueSnapshot("PAY-9", "PAY", "Task", "Open", "s", "d", "https://jira/PAY-9", DateTimeOffset.UtcNow, [], [], null, null, [])],
                DateTimeOffset.UtcNow,
                Ct);
        }

        var issueId = IssueId.For(ws, "PAY-9").Value;
        var changed = await SaveAsync(ws, CommitLink(repo, key: "PAY-9", targetKind: EntityKind.Issue, targetId: issueId));
        Assert.Equal(1, changed);

        var after = Assert.Single(await RowsAsync(ws));
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(EntityKind.Issue, after.TargetKind);
        Assert.Equal(issueId, after.TargetId);
        Assert.Null(after.TargetExternalKey);
        Assert.Equal(before.LinkEvidence, after.LinkEvidence);

        // A third identical run changes nothing.
        Assert.Equal(0, await SaveAsync(ws, CommitLink(repo, key: "PAY-9", targetKind: EntityKind.Issue, targetId: issueId)));
        Assert.Single(await RowsAsync(ws));
    }

    [Fact]
    public async Task Running_save_twice_keeps_ids_and_row_count()
    {
        var (ws, repo) = await SeedAsync();
        var links = new[] { CommitLink(repo, key: "PAY-1"), CommitLink(repo, key: "PAY-2"), SectionLink(ws, repo, "PAY-3", 1, 4) };

        Assert.Equal(3, await SaveAsync(ws, links));
        var first = (await RowsAsync(ws)).Select(r => r.Id).ToList();
        Assert.Equal(0, await SaveAsync(ws, links));
        var second = (await RowsAsync(ws)).Select(r => r.Id).ToList();

        Assert.Equal(3, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Identical_input_in_two_workspaces_is_isolated_by_workspace_query()
    {
        var (wsA, repoA) = await SeedAsync();
        var (wsB, repoB) = await SeedAsync();
        await SaveAsync(wsA, CommitLink(repoA));
        await SaveAsync(wsB, CommitLink(repoB));

        var rowsA = await RowsAsync(wsA);
        var rowsB = await RowsAsync(wsB);
        Assert.Single(rowsA);
        Assert.Single(rowsB);
        Assert.NotEqual(rowsA[0].Id, rowsB[0].Id);

        // A context scoped to workspace A (the ICurrentWorkspace query filter) sees none of B's links.
        await using var scoped = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options,
            new FixedWorkspace(wsA));
        var visible = await scoped.Relationships.AsNoTracking().Where(r => r.Origin == Origin.SourceLink).ToListAsync(Ct);
        Assert.Contains(visible, r => r.WorkspaceId == wsA);
        Assert.DoesNotContain(visible, r => r.WorkspaceId == wsB);
    }

    [Fact]
    public async Task Rows_of_an_older_document_version_are_not_touched_by_a_newer_one()
    {
        var (ws, repo) = await SeedAsync();
        await SaveAsync(ws, SectionLink(ws, repo, "PAY-3", 1, 4));
        var before = Assert.Single(await RowsAsync(ws));

        await SaveAsync(ws, SectionLink(ws, repo, "PAY-3", 2, 6));

        var rows = await RowsAsync(ws);
        Assert.Equal(2, rows.Count);
        Assert.Equivalent(before, rows.Single(r => r.Id == before.Id));
        Assert.Equal(2, rows.Single(r => r.Id != before.Id).LinkEvidence!.DocumentVersion);
    }

    [Fact]
    public async Task Indexed_files_returns_only_current_files_of_the_same_repository_and_workspace()
    {
        var (ws, repo) = await SeedAsync();
        var (otherWs, otherRepoInWs) = await SeedAsync();
        var (_, sameWsOtherRepo) = await SeedAsync(ws);

        await using (var db = postgres.CreateContext())
        {
            db.Files.AddRange(
                NewFile(ws, repo, "src/current.cs", null),
                NewFile(ws, repo, "src/closed.cs", 3),
                NewFile(ws, sameWsOtherRepo, "src/other-repo.cs", null),
                NewFile(otherWs, otherRepoInWs, "src/other-ws.cs", null));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateContext();
        var found = await new LinkStore(read).GetIndexedFilesAsync(
            ws,
            repo,
            ["src/current.cs", "src/closed.cs", "src/other-repo.cs", "src/other-ws.cs", "src/CURRENT.cs"],
            Ct);

        var only = Assert.Single(found);
        Assert.Equal("src/current.cs", only.Key);
        Assert.Equal(FileId.For(repo, "src/current.cs", 1).Value, only.Value);
    }

    [Fact]
    public async Task Known_project_keys_come_from_issues_and_checkpoints_of_the_workspace_only()
    {
        var (ws, _) = await SeedAsync();
        var (otherWs, _) = await SeedAsync();

        await using (var db = postgres.CreateContext())
        {
            var store = new IssueStore(db, TimeProvider.System);
            await store.SaveRunAsync(
                ws,
                "PAY",
                [new IssueSnapshot("PAY-1", "PAY", "Task", "Open", "s", "d", "u", DateTimeOffset.UtcNow, [], [], null, null, [])],
                DateTimeOffset.UtcNow,
                Ct);
            await store.SaveRunAsync(ws, "OPS", [], DateTimeOffset.UtcNow, Ct);
            await store.SaveRunAsync(otherWs, "OTHER", [], DateTimeOffset.UtcNow, Ct);
        }

        await using var read = postgres.CreateContext();
        var keys = await new LinkStore(read).GetKnownProjectKeysAsync(ws, Ct);

        Assert.Equal(["OPS", "PAY"], keys.Order().ToArray());
        var existing = await new LinkStore(read).GetExistingIssueKeysAsync(ws, ["PAY-1", "PAY-2"], Ct);
        Assert.Equal(["PAY-1"], existing.ToArray());
    }

    [Fact]
    public async Task Document_lookup_returns_the_active_document_with_section_ranges_of_its_version()
    {
        var (ws, repo) = await SeedAsync();
        var docId = DocumentId.For(ws, repo, "docs/a.md");
        await using (var db = postgres.CreateContext())
        {
            db.Documents.Add(new Document { Id = docId, WorkspaceId = ws, RepositoryId = repo, SourcePath = "docs/a.md", ContentHash = "h", Version = 2 });
            db.Documents.Add(new Document { Id = DocumentId.For(ws, repo, "docs/off.md"), WorkspaceId = ws, RepositoryId = repo, SourcePath = "docs/off.md", ContentHash = "h", Version = 1, IsActive = false });
            db.Sections.Add(NewSection(ws, repo, docId, 0, 0, 1, 3, 2));
            db.Sections.Add(NewSection(ws, repo, docId, 1, 1, 4, 9, 2));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateContext();
        var store = new LinkStore(read);
        var info = await store.GetDocumentAsync(ws, repo, "docs/a.md", Ct);

        Assert.NotNull(info);
        Assert.Equal(docId, info.Id);
        Assert.Equal(2, info.Version);
        Assert.Equal("h", info.ContentHash);
        Assert.Equal([(0, 1, 3), (1, 4, 9)], info.Sections.Select(s => (s.Level, s.StartLine, s.EndLine)).ToArray());
        Assert.Null(await store.GetDocumentAsync(ws, repo, "docs/off.md", Ct));
        Assert.Null(await store.GetDocumentAsync(ws, repo, "docs/none.md", Ct));
    }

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

    private static Section NewSection(WorkspaceId ws, RepositoryId repo, DocumentId doc, int ordinal, int level, int start, int end, int version) =>
        new()
        {
            Id = SectionId.For(doc, ordinal),
            WorkspaceId = ws,
            DocumentId = doc,
            RepositoryId = repo,
            SourcePath = "docs/a.md",
            ContentHash = "h",
            Version = version,
            Ordinal = ordinal,
            Level = level,
            Title = level == 0 ? "" : "T",
            Text = "t",
            StartLine = start,
            EndLine = end,
        };

    private sealed class FixedWorkspace(WorkspaceId id) : CodebaseIntelligence.Application.Abstractions.ICurrentWorkspace
    {
        public WorkspaceId? WorkspaceId { get; set; } = id;
    }
}
