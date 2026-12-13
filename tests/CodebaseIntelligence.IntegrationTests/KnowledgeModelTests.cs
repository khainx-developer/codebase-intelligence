using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class KnowledgeModelTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Commit = "abc123abc123abc123abc123abc123abc123abcd";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (Workspace Workspace, Repository Repo) NewScope(string name = "payments")
    {
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspace.Id,
            Name = name,
            Location = "https://example.invalid/payments.git",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        return (workspace, repo);
    }

    private static SourceFile NewFile(Repository repo, string path, int validFromVersion = 1) => new()
    {
        Id = FileId.For(repo.Id, path, validFromVersion),
        WorkspaceId = repo.WorkspaceId,
        RepositoryId = repo.Id,
        Path = path,
        Language = SourceLanguage.CSharp,
        ContentHash = new string('a', 64),
        SizeBytes = 10,
        CommitSha = Commit,
        ValidFromVersion = validFromVersion,
    };

    private static Symbol NewSymbol(Repository repo, SourceFile file, string key, string name, string qualified, SymbolKind kind = SymbolKind.Class) => new()
    {
        Id = SymbolId.For(repo.Id, key),
        WorkspaceId = repo.WorkspaceId,
        RepositoryId = repo.Id,
        FileId = file.Id,
        Key = key,
        Name = name,
        QualifiedName = qualified,
        Kind = kind,
        Language = SourceLanguage.CSharp,
        Evidence = new SourceEvidence(file.Id, Commit, 10, 42),
        ExtractionMethod = "roslyn-semantic",
        AnalyzerVersion = "1.0.0",
        ValidFromVersion = 1,
    };

    [Fact]
    public async Task Model_has_no_pending_changes_relative_to_migrations()
    {
        await using var db = postgres.CreateContext();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
    }

    [Fact]
    public async Task Symbol_roundtrips_with_evidence_and_typed_ids()
    {
        var (workspace, repo) = NewScope();
        var file = NewFile(repo, "src/PaymentService.cs");
        var symbol = NewSymbol(repo, file, "T:Payments.PaymentService", "PaymentService", "Payments.PaymentService");

        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file, symbol);
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateContext();
        var loaded = await read.Symbols.AsNoTracking().SingleAsync(s => s.Id == symbol.Id, Ct);
        Assert.Equal(workspace.Id, loaded.WorkspaceId);
        Assert.Equal(SymbolKind.Class, loaded.Kind);
        Assert.Equal(new SourceEvidence(file.Id, Commit, 10, 42), loaded.Evidence);
    }

    [Fact]
    public async Task Upserting_the_same_deterministic_symbol_twice_does_not_duplicate()
    {
        var (workspace, repo) = NewScope();
        var file = NewFile(repo, "src/A.cs");
        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file);
            await db.SaveChangesAsync(Ct);
        }

        for (var run = 0; run < 2; run++)
        {
            await using var db = postgres.CreateContext();
            var symbol = NewSymbol(repo, file, "T:Payments.A", "A", "Payments.A");
            var existing = await db.Symbols.FindAsync([symbol.Id], Ct);
            if (existing is null)
            {
                db.Symbols.Add(symbol);
            }
            else
            {
                existing.Name = symbol.Name;
            }

            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateContext();
        Assert.Equal(1, await read.Symbols.CountAsync(s => s.RepositoryId == repo.Id, Ct));
    }

    [Fact]
    public async Task Duplicate_symbol_id_is_rejected_by_the_database()
    {
        var (workspace, repo) = NewScope();
        var file = NewFile(repo, "src/A.cs");
        var symbol = NewSymbol(repo, file, "T:Payments.A", "A", "Payments.A");
        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file, symbol);
            await db.SaveChangesAsync(Ct);
        }

        await using var again = postgres.CreateContext();
        again.Symbols.Add(NewSymbol(repo, file, "T:Payments.A", "A", "Payments.A"));
        await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Full_text_search_finds_symbols_and_files_within_the_workspace_only()
    {
        var (workspace, repo) = NewScope();
        var (otherWorkspace, otherRepo) = NewScope("other");
        var file = NewFile(repo, "src/Billing/PaymentService.cs");
        var otherFile = NewFile(otherRepo, "src/Billing/PaymentService.cs");

        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file, otherWorkspace, otherRepo, otherFile);
            db.Add(NewSymbol(repo, file, "T:Payments.PaymentService", "PaymentService", "Payments.PaymentService"));
            db.Add(NewSymbol(otherRepo, otherFile, "T:Payments.PaymentService", "PaymentService", "Payments.PaymentService"));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateContext();
        var symbolHits = await read.Symbols
            .Where(s => s.WorkspaceId == workspace.Id)
            .Where(s => EF.Property<NpgsqlTypes.NpgsqlTsVector>(s, "SearchVector").Matches(EF.Functions.PlainToTsQuery("simple", "PaymentService")))
            .ToListAsync(Ct);
        var fileHits = await read.Files
            .Where(f => f.WorkspaceId == workspace.Id)
            .Where(f => EF.Property<NpgsqlTypes.NpgsqlTsVector>(f, "SearchVector").Matches(EF.Functions.PlainToTsQuery("simple", "Billing")))
            .ToListAsync(Ct);

        Assert.Single(symbolHits);
        Assert.Equal(repo.Id, symbolHits[0].RepositoryId);
        Assert.Single(fileHits);
    }

    [Fact]
    public async Task Relationship_requires_exactly_one_kind_of_target()
    {
        var (workspace, repo) = NewScope();
        var file = NewFile(repo, "src/A.cs");
        var caller = NewSymbol(repo, file, "M:Payments.A.Run", "Run", "Payments.A.Run", SymbolKind.Method);
        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file, caller);
            await db.SaveChangesAsync(Ct);
        }

        Relationship Make(Guid? targetId, string? external) => new()
        {
            Id = RelationshipId.For(EntityKind.Symbol, caller.Id.Value, RelationshipType.Calls, targetId is null ? null : EntityKind.Symbol, targetId, external),
            WorkspaceId = workspace.Id,
            RepositoryId = repo.Id,
            SourceKind = EntityKind.Symbol,
            SourceId = caller.Id.Value,
            Type = RelationshipType.Calls,
            TargetKind = targetId is null ? null : EntityKind.Symbol,
            TargetId = targetId,
            TargetExternalKey = external,
            Origin = Origin.Deterministic,
            Confidence = Confidence.High,
            Evidence = new SourceEvidence(file.Id, Commit, 12, 12),
            ExtractionMethod = "roslyn-semantic",
            AnalyzerVersion = "1.0.0",
            ValidFromVersion = 1,
        };

        await using (var ok = postgres.CreateContext())
        {
            ok.Relationships.Add(Make(null, "M:System.Console.WriteLine(System.String)"));
            await ok.SaveChangesAsync(Ct);
        }

        await using var neither = postgres.CreateContext();
        neither.Relationships.Add(Make(null, null));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => neither.SaveChangesAsync(Ct));
        Assert.Equal("ck_relationships_target", (ex.InnerException as PostgresException)?.ConstraintName);
    }

    [Fact]
    public async Task Deleting_a_repository_removes_its_knowledge()
    {
        var (workspace, repo) = NewScope();
        var file = NewFile(repo, "src/A.cs");
        await using (var db = postgres.CreateContext())
        {
            db.AddRange(workspace, repo, file, NewSymbol(repo, file, "T:A", "A", "A"));
            await db.SaveChangesAsync(Ct);
        }

        await using var del = postgres.CreateContext();
        await del.Repositories.Where(r => r.Id == repo.Id).ExecuteDeleteAsync(Ct);

        Assert.Equal(0, await del.Symbols.CountAsync(s => s.RepositoryId == repo.Id, Ct));
        Assert.Equal(0, await del.Files.CountAsync(f => f.RepositoryId == repo.Id, Ct));
    }
}
