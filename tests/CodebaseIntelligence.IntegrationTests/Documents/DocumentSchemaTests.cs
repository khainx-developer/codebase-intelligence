using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Documents;

public sealed class DocumentSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Schema_has_workspace_columns_unique_path_index_and_no_pending_model_changes()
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

        Assert.Equal("NO", await IsNullableAsync(db, "documents", "WorkspaceId"));
        Assert.Equal("NO", await IsNullableAsync(db, "documents", "RepositoryId"));
        Assert.Equal("NO", await IsNullableAsync(db, "sections", "WorkspaceId"));

        Assert.Equal(
            ["WorkspaceId", "RepositoryId", "SourcePath"],
            await UniqueIndexColumnsAsync(db, "documents", "IX_documents_WorkspaceId_RepositoryId_SourcePath"));
        Assert.Equal(
            ["DocumentId", "Ordinal"],
            await UniqueIndexColumnsAsync(db, "sections", "IX_sections_DocumentId_Ordinal"));

        // The unique path index must actually reject a duplicate, not just exist.
        var path = "docs/a.md";
        db.Documents.Add(NewDocument(workspace.Id, repository.Id, path));
        await db.SaveChangesAsync(Ct);
        db.Documents.Add(NewDocument(workspace.Id, repository.Id, path, Guid.NewGuid()));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

        await using var fresh = postgres.CreateContext();
        Assert.False(fresh.Database.HasPendingModelChanges());
    }

    private static Document NewDocument(WorkspaceId workspace, RepositoryId repository, string path, Guid? idSeed = null) =>
        new()
        {
            Id = idSeed is { } seed ? new DocumentId(seed) : DocumentId.For(workspace, repository, path),
            WorkspaceId = workspace,
            RepositoryId = repository,
            SourcePath = path,
            ContentHash = new string('a', 64),
            Version = 1,
        };

    private static async Task<string> IsNullableAsync(Infrastructure.Persistence.AppDbContext db, string table, string column) =>
        await db.Database.SqlQuery<string>(
            $"""
             SELECT is_nullable AS "Value"
             FROM information_schema.columns
             WHERE table_schema = 'public' AND table_name = {table} AND column_name = {column}
             """).SingleAsync(Ct);

    private static async Task<List<string>> UniqueIndexColumnsAsync(Infrastructure.Persistence.AppDbContext db, string table, string indexName) =>
        await db.Database.SqlQuery<string>(
            $"""
             SELECT a.attname AS "Value"
             FROM pg_index i
             JOIN pg_class t ON t.oid = i.indrelid
             JOIN pg_class ic ON ic.oid = i.indexrelid
             JOIN LATERAL unnest(i.indkey) WITH ORDINALITY AS k(attnum, ord) ON true
             JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
             WHERE t.relname = {table} AND ic.relname = {indexName} AND i.indisunique
             ORDER BY k.ord
             """).ToListAsync(Ct);
}
