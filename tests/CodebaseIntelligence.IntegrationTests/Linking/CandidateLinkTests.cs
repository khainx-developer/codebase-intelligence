using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Connectors.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Documents;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Linking;

public sealed class CandidateLinkTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IDisposable
{
    private const string Doc = "# Orders\nSee `src/Orders/OrderService.cs` and PAY-9.\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ci-candidate-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<(WorkspaceId Workspace, RepositoryId Repository, FileId File)> SeedAsync()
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
        var file = new SourceFile
        {
            Id = FileId.For(repository.Id, "src/Orders/OrderService.cs", 1),
            WorkspaceId = workspace.Id,
            RepositoryId = repository.Id,
            Path = "src/Orders/OrderService.cs",
            ContentHash = "x",
            CommitSha = "abc",
            ValidFromVersion = 1,
        };
        db.AddRange(workspace, repository);
        db.Files.Add(file);
        await db.SaveChangesAsync(Ct);

        await new IssueStore(db, TimeProvider.System).SaveRunAsync(
            workspace.Id,
            "PAY",
            [new IssueSnapshot("PAY-9", "PAY", "Task", "Open", "s", "d", "u", DateTimeOffset.UtcNow, [], [], null, null, [])],
            DateTimeOffset.UtcNow,
            Ct);
        return (workspace.Id, repository.Id, file.Id);
    }

    private async Task IngestDocumentAsync(WorkspaceId workspace, RepositoryId repository, string text)
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        await File.WriteAllTextAsync(Path.Combine(_root, "docs", "a.md"), text, Ct);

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

    private async Task<List<Relationship>> CandidateRowsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace && r.Origin == Origin.Candidate)
            .OrderBy(r => r.Id)
            .ToListAsync(Ct);
    }

    /// <summary>xmin changes on every write, so equal values prove the row was not rewritten.</summary>
    private async Task<List<string>> CandidateXminsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return await db.Database.SqlQuery<string>(
            $"""
             SELECT r.xmin::text || ' ' || row_to_json(r)::text AS "Value"
             FROM relationships r
             WHERE r."WorkspaceId" = {workspace.Value} AND r."Origin" = 'Candidate'
             ORDER BY r."Id"
             """).ToListAsync(Ct);
    }

    [Fact]
    public async Task Key_and_file_in_one_section_become_a_candidate_with_provenance_and_never_a_fact()
    {
        var (workspace, repository, file) = await SeedAsync();

        await IngestDocumentAsync(workspace, repository, Doc);

        var candidate = Assert.Single(await CandidateRowsAsync(workspace));
        Assert.Equal(Origin.Candidate, candidate.Origin);
        Assert.Equal(RelationshipType.RelatesToFile, candidate.Type);
        Assert.Equal(EntityKind.Issue, candidate.SourceKind);
        Assert.Equal(IssueId.For(workspace, "PAY-9").Value, candidate.SourceId);
        Assert.Equal(EntityKind.File, candidate.TargetKind);
        Assert.Equal(file.Value, candidate.TargetId);
        Assert.Equal(Confidence.Low, candidate.Confidence);
        Assert.Equal(Confidence.Low, candidate.CandidateConfidence);
        Assert.Equal(LinkReviewStatus.Proposed, candidate.CandidateStatus);
        Assert.Equal(repository, candidate.RepositoryId);
        Assert.Equal(EntityKind.Section, candidate.LinkEvidence!.SourceKind);
        Assert.Equal("PAY-9", candidate.LinkEvidence.JiraKey);
        Assert.Equal(repository.ToString(), candidate.LinkEvidence.Repository);
        Assert.NotNull(candidate.LinkEvidence.DocumentVersion);

        // The stated Jira and file mentions remain facts-with-provenance, separate from the candidate.
        await using var db = postgres.CreateContext();
        var stated = await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace && r.Origin == Origin.SourceLink)
            .Select(r => r.Type)
            .ToListAsync(Ct);
        Assert.Contains(RelationshipType.MentionsIssue, stated);
        Assert.Contains(RelationshipType.MentionsFile, stated);
    }

    [Fact]
    public async Task Key_and_type_name_in_one_section_become_a_candidate_for_the_declaring_file_in_the_database()
    {
        var (workspace, repository, file) = await SeedAsync();
        await using (var db = postgres.CreateContext())
        {
            db.Symbols.Add(new Symbol
            {
                Id = SymbolId.For(repository, "k:OrderService"),
                WorkspaceId = workspace,
                RepositoryId = repository,
                FileId = file,
                Key = "k:OrderService",
                Name = "OrderService",
                QualifiedName = "Orders.OrderService",
                Kind = SymbolKind.Class,
                Language = SourceLanguage.CSharp,
                Evidence = new SourceEvidence(file, "abc", 1, 5),
                ExtractionMethod = "test",
                AnalyzerVersion = "0",
                ValidFromVersion = 1,
            });
            await db.SaveChangesAsync(Ct);
        }

        await IngestDocumentAsync(workspace, repository, "# Orders\nPAY-9 changes OrderService behaviour.\n");

        var candidate = Assert.Single(await CandidateRowsAsync(workspace));
        Assert.Equal(RelationshipType.RelatesToFile, candidate.Type);
        Assert.Equal(EntityKind.File, candidate.TargetKind);
        Assert.Equal(file.Value, candidate.TargetId);
        Assert.Equal(Confidence.Low, candidate.CandidateConfidence);
        Assert.Equal(2, candidate.LinkEvidence!.StartLine);
        Assert.Equal("PAY-9", candidate.LinkEvidence.JiraKey);
    }

    [Fact]
    public async Task Re_ingesting_identical_documents_adds_and_rewrites_no_candidate_rows()
    {
        var (workspace, repository, _) = await SeedAsync();
        await IngestDocumentAsync(workspace, repository, Doc);
        var before = await CandidateXminsAsync(workspace);

        await IngestDocumentAsync(workspace, repository, Doc);

        Assert.Single(before);
        Assert.Equal(before, await CandidateXminsAsync(workspace));
    }

    [Fact]
    public async Task Candidate_reads_are_isolated_to_their_workspace()
    {
        var (workspaceA, repositoryA, _) = await SeedAsync();
        var (workspaceB, repositoryB, _) = await SeedAsync();
        await IngestDocumentAsync(workspaceA, repositoryA, Doc);
        await IngestDocumentAsync(workspaceB, repositoryB, Doc);

        await using var db = postgres.CreateContext();
        var store = new LinkStore(db);

        var inA = await store.GetCandidateLinksAsync(workspaceA, "PAY-9", Ct);
        var inB = await store.GetCandidateLinksAsync(workspaceB, "PAY-9", Ct);

        var rowA = Assert.Single(inA);
        var rowB = Assert.Single(inB);
        Assert.Equal(repositoryA.ToString(), rowA.Evidence.Repository);
        Assert.Equal(repositoryB.ToString(), rowB.Evidence.Repository);
        Assert.Equal("src/Orders/OrderService.cs", rowA.Path);
        Assert.Equal(LinkReviewStatus.Proposed, rowA.Status);
        Assert.Equal(Confidence.Low, rowA.Confidence);

        // An issue key that exists only in another workspace reads nothing here.
        Assert.Empty(await store.GetCandidateLinksAsync(WorkspaceId.New(), "PAY-9", Ct));
    }

    [Fact]
    public async Task Source_comment_links_are_stored_once_per_commit_and_keep_their_rows_on_rerun()
    {
        var (workspace, repository, file) = await SeedAsync();
        await using (var db = postgres.CreateContext())
        {
            db.SourceChunks.Add(NewChunk(workspace, repository, file, "CSharp", "abc123", "// Refunds are tracked in PAY-9\nvar x = \"PAY-8\";\n"));
            db.SourceChunks.Add(NewChunk(workspace, repository, file, "Markdown", "abc123", "# notes PAY-7 in prose\n"));
            await db.SaveChangesAsync(Ct);
        }

        await LinkSourceCommentsAsync(workspace, repository);
        var first = await SourceCommentRowsAsync(workspace);
        var xminsBefore = await SourceCommentXminsAsync(workspace);

        await LinkSourceCommentsAsync(workspace, repository);

        var row = Assert.Single(first);
        Assert.Equal(EntityKind.File, row.SourceKind);
        Assert.Equal(LinkSourceIds.ForSourceFile(repository.ToString(), "src/Orders/OrderService.cs", "abc123"), row.SourceId);
        Assert.Equal(Origin.SourceLink, row.Origin);
        Assert.Equal(EntityKind.Issue, row.TargetKind);
        Assert.Equal(IssueId.For(workspace, "PAY-9").Value, row.TargetId);
        Assert.Equal("abc123", row.LinkEvidence!.CommitSha);
        Assert.Equal(1, row.LinkEvidence.StartLine);

        // The second run must not rewrite the row: xmin is unchanged.
        Assert.Single(xminsBefore);
        Assert.Equal(xminsBefore, await SourceCommentXminsAsync(workspace));
    }

    private static SourceChunk NewChunk(WorkspaceId workspace, RepositoryId repository, FileId file, string language, string sha, string text) =>
        new()
        {
            Id = new ChunkId(Guid.NewGuid()),
            WorkspaceId = workspace,
            RepositoryId = repository,
            Kind = ChunkKind.Symbol,
            FileId = file,
            Path = "src/Orders/OrderService.cs",
            Language = language,
            PartIndex = 0,
            StartLine = 1,
            EndLine = 2,
            CommitSha = sha,
            Text = text,
            ContentHash = new string('a', 64),
            TokenEstimate = 10,
            ValidFromVersion = 1,
            LastSeenVersion = 1,
        };

    private async Task LinkSourceCommentsAsync(WorkspaceId workspace, RepositoryId repository)
    {
        await using var db = postgres.CreateContext();
        await new ExplicitLinkService(new LinkStore(db)).LinkSourceCommentsAsync(workspace, repository, Ct);
    }

    private async Task<List<Relationship>> SourceCommentRowsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return await db.Relationships.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace && r.SourceKind == EntityKind.File)
            .OrderBy(r => r.Id)
            .ToListAsync(Ct);
    }

    private async Task<IReadOnlyList<string>> SourceCommentXminsAsync(WorkspaceId workspace)
    {
        await using var db = postgres.CreateContext();
        return await db.Database.SqlQuery<string>(
            $"""SELECT xmin::text AS "Value" FROM relationships WHERE "WorkspaceId" = {workspace.Value} AND "SourceKind" = 'File' ORDER BY "Id" """)
            .ToListAsync(Ct);
    }
}
