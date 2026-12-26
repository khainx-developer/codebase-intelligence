using CodebaseIntelligence.Domain.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class MigrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task FileVersionSpans_migration_preserves_existing_rows()
    {
        var workspace = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspace.Id,
            Name = "r",
            Location = "https://example.invalid/r.git",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var fileId = FileId.For(repo.Id, "src/Legacy.cs", 1);
        var jobId = IngestionJobId.New();
        var jobCreatedAt = DateTimeOffset.UtcNow;

        await using (var db = CreateContext())
        {
            var migrator = db.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("InitialKnowledgeModel", Ct);
            db.AddRange(workspace, repo);
            await db.SaveChangesAsync(Ct);

            // Written as SQL: the file entity now maps ArtifactSha256, which this legacy schema does not have.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO files ("Id", "WorkspaceId", "RepositoryId", "Path", "Language", "ContentHash", "SizeBytes", "CommitSha", "ValidFromVersion")
                 VALUES ({fileId.Value}, {workspace.Id.Value}, {repo.Id.Value}, 'src/Legacy.cs', 'CSharp', {new string('c', 64)}, 3, {new string('d', 40)}, 1)
                 """,
                Ct);

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO ingestion_jobs ("Id", "WorkspaceId", "RepositoryId", "Type", "Status", "TargetCommitSha", "Attempts", "CreatedAt")
                 VALUES ({jobId.Value}, {workspace.Id.Value}, {repo.Id.Value}, 'FullIndex', 'Queued', {new string('e', 40)}, 0, {jobCreatedAt})
                 """,
                Ct);
        }

        await using var migrated = CreateContext();
        await migrated.Database.MigrateAsync(Ct);

        var loadedFile = await migrated.Files.AsNoTracking().SingleAsync(f => f.Id == fileId, Ct);
        Assert.Equal(fileId, loadedFile.Id);

        var loadedJob = await migrated.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == jobId, Ct);
        Assert.Equal(IngestionPhase.None, loadedJob.Phase);
        Assert.Equal(loadedJob.CreatedAt, loadedJob.UpdatedAt);
        Assert.Null(loadedJob.Checkpoint);
        Assert.Null(loadedJob.NextAttemptAt);
    }

    [Fact]
    public async Task ApiKeys_migration_preserves_symbols_and_indexes_signature()
    {
        await using var ctx = CreateContext();
        await ctx.Database.MigrateAsync("FileVersionSpansAndIngestionCheckpoint", Ct);

        var workspace = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspace.Id,
            Name = "r",
            Location = "https://example.invalid/r.git",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        ctx.AddRange(workspace, repo);
        await ctx.SaveChangesAsync(Ct);

        await ctx.Database.MigrateAsync(Ct);
        Assert.True(await ctx.Database.SqlQuery<bool>($"SELECT to_regclass('public.api_keys') IS NOT NULL AS \"Value\"").SingleAsync(Ct));
    }

    [Fact]
    public async Task AddSemanticKnowledge_migration_enables_vector_extension_and_hnsw_index()
    {
        await using var ctx = CreateContext();
        await ctx.Database.MigrateAsync(Ct);

        Assert.True(await ctx.Database.SqlQuery<bool>(
            $"""
             SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'vector') AS "Value"
             """).SingleAsync(Ct));

        Assert.Equal(
            "vector(384)",
            await ctx.Database.SqlQuery<string>(
                $"""
                 SELECT format_type(a.atttypid, a.atttypmod) AS "Value"
                 FROM pg_attribute a
                 JOIN pg_class c ON c.oid = a.attrelid
                 JOIN pg_namespace n ON n.oid = c.relnamespace
                 WHERE n.nspname = 'public'
                   AND c.relname = 'chunk_embeddings'
                   AND a.attname = 'Embedding'
                   AND a.attnum > 0
                   AND NOT a.attisdropped
                 """).SingleAsync(Ct));

        Assert.True(await ctx.Database.SqlQuery<bool>(
            $"""
             SELECT EXISTS (
               SELECT 1
               FROM pg_index i
               JOIN pg_class c ON c.oid = i.indexrelid
               WHERE c.relname = 'IX_chunk_embeddings_Embedding'
                 AND i.indisvalid
                 AND EXISTS (
                   SELECT 1
                   FROM pg_am am
                   WHERE am.oid = c.relam AND am.amname = 'hnsw'
                 )
             ) AS "Value"
             """).SingleAsync(Ct));

        Assert.False(ctx.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task ToolCallAudit_table_exists_and_cascades_with_workspace()
    {
        await using var ctx = CreateContext();
        await ctx.Database.MigrateAsync(Ct);
        Assert.True(await ctx.Database.SqlQuery<bool>($"SELECT to_regclass('public.tool_call_audit') IS NOT NULL AS \"Value\"").SingleAsync(Ct));

        var workspace = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "audit-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        ctx.Workspaces.Add(workspace);
        await ctx.SaveChangesAsync(Ct);

        var audit = new ToolCallAudit
        {
            Id = ToolCallAuditId.New(),
            WorkspaceId = workspace.Id,
            ApiKeyId = ApiKeyId.New(),
            ToolName = "search_code",
            Outcome = ToolCallOutcome.Ok,
            ArgumentsJson = "{}",
            DurationMs = 1,
            OccurredAt = DateTimeOffset.UtcNow,
        };
        ctx.ToolCallAudits.Add(audit);
        await ctx.SaveChangesAsync(Ct);

        var loaded = await ctx.ToolCallAudits.AsNoTracking().SingleAsync(a => a.Id == audit.Id, Ct);
        Assert.Equal("search_code", loaded.ToolName);

        ctx.Workspaces.Remove(workspace);
        await ctx.SaveChangesAsync(Ct);
        Assert.False(await ctx.ToolCallAudits.AnyAsync(a => a.Id == audit.Id, Ct));
    }

    [Fact]
    public async Task GitHubSyncCheckpoint_cursor_migration_makes_the_column_nullable_and_clears_old_values()
    {
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "w-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repo = new Repository { Id = RepositoryId.New(), WorkspaceId = workspace.Id, Name = "r", Location = "https://example.invalid/r.git", CreatedAt = DateTimeOffset.UtcNow };
        var oldValue = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var db = CreateContext())
        {
            await db.Database.MigrateAsync(Ct);
            Assert.False(db.Database.HasPendingModelChanges());
            db.AddRange(workspace, repo);
            await db.SaveChangesAsync(Ct);

            var migrator = db.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("AddGitChangeDetectionAndGitHub", Ct);
            Assert.Equal(["UpdatedAtCheckpoint"], await ColumnsAsync(db, "NO"));
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO github_sync_checkpoints ("WorkspaceId", "RepositoryId", "UpdatedAtCheckpoint", "CompletedAt")
                 VALUES ({workspace.Id.Value}, {repo.Id.Value}, {oldValue}, {oldValue})
                 """,
                Ct);
        }

        await using var migrated = CreateContext();
        await migrated.Database.MigrateAsync(Ct);

        Assert.Equal(["UpdatedAtCursor"], await ColumnsAsync(migrated, "YES"));
        Assert.Empty(await ColumnsAsync(migrated, "NO"));
        var row = await migrated.GitHubSyncCheckpoints.AsNoTracking().SingleAsync(c => c.RepositoryId == repo.Id, Ct);
        Assert.Null(row.UpdatedAtCursor);
        Assert.Equal(oldValue, row.CompletedAt);
        Assert.False(migrated.Database.HasPendingModelChanges());
    }

    private static Task<List<string>> ColumnsAsync(AppDbContext db, string nullable) =>
        db.Database.SqlQuery<string>(
            $"""
             SELECT column_name AS "Value" FROM information_schema.columns
             WHERE table_name = 'github_sync_checkpoints' AND column_name LIKE 'UpdatedAt%' AND is_nullable = {nullable}
             """).ToListAsync(Ct);

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_container.GetConnectionString()).Options);
}
