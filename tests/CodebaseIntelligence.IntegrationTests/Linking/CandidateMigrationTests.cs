using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CodebaseIntelligence.IntegrationTests.Linking;

/// <summary>Runs the schema in a fresh database so the upgrade path from the link-evidence migration is really exercised.</summary>
public sealed class CandidateMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string PreviousMigration = "20261218082549_AddRelationshipLinkEvidence";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upgrade_keeps_existing_source_link_rows_valid_and_enforces_the_candidate_contract()
    {
        var database = "upgrade_" + Guid.NewGuid().ToString("N");
        await CreateDatabaseAsync(database);
        try
        {
            var options = OptionsFor(database);
            var workspace = WorkspaceId.New();
            var repository = RepositoryId.New();
            var linkId = Guid.NewGuid();

            await using (var db = new AppDbContext(options))
            {
                await db.Database.GetService<IMigrator>().MigrateAsync(PreviousMigration, Ct);
                db.Add(new Workspace { Id = workspace, Name = "ws-" + database, CreatedAt = DateTimeOffset.UtcNow });
                db.Add(new Repository { Id = repository, WorkspaceId = workspace, Name = "repo", Location = "file:///repo", CreatedAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync(Ct);

                // A row written before the candidate columns existed, in the shape that schema accepts.
                var json = $$"""{"Repository":"{{repository}}","SourceKind":"Commit","Reference":"abc123","DocumentVersion":null,"CommitSha":"abc123","StartLine":1,"EndLine":1,"JiraKey":"PAY-9"}""";
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     INSERT INTO relationships ("Id", "WorkspaceId", "RepositoryId", "SourceKind", "SourceId", "Type", "TargetKind", "TargetId", "TargetExternalKey",
                                                "Origin", "Confidence", "ExtractionMethod", "AnalyzerVersion", "ValidFromVersion", "ValidToVersion",
                                                "Evidence_CommitSha", "Evidence_StartLine", "Evidence_EndLine", "Evidence_FileId", "LinkEvidence")
                     VALUES ({linkId}, {workspace.Value}, {repository.Value}, 'Commit', {Guid.NewGuid()}, 'MentionsIssue', NULL, NULL, 'PAY-9',
                             'SourceLink', 'High', 'explicit-link/v1', 'linker/1', 0, NULL,
                             'link:commit:abc123', 1, 1, NULL, {json}::jsonb)
                     """,
                    Ct);
            }

            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync(Ct);
                Assert.False(db.Database.HasPendingModelChanges());

                var row = await db.Relationships.AsNoTracking().SingleAsync(r => r.Id == new RelationshipId(linkId), Ct);
                Assert.Equal(Origin.SourceLink, row.Origin);
                Assert.Equal("PAY-9", row.TargetExternalKey);
                Assert.NotNull(row.LinkEvidence);
                Assert.Null(row.CandidateConfidence);
                Assert.Null(row.CandidateStatus);
            }

            // The new contract: a candidate is accepted with provenance and a review status, and refused without them.
            var evidence = new LinkEvidence("repo", EntityKind.Section, "docs/a.md", 1, null, 2, 2, "PAY-9");
            await using (var db = new AppDbContext(options))
            {
                var stored = await new LinkStore(db).SaveCandidatesAsync(
                    workspace,
                    [new CandidateLinkRecord(repository, "PAY-9", Guid.NewGuid(), "src/a.cs", evidence, Confidence.Low)],
                    Ct);
                Assert.Equal(1, stored);
            }

            await using (var db = new AppDbContext(options))
            {
                await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     INSERT INTO relationships ("Id", "WorkspaceId", "RepositoryId", "SourceKind", "SourceId", "Type", "TargetKind", "TargetId", "TargetExternalKey",
                                                "Origin", "Confidence", "ExtractionMethod", "AnalyzerVersion", "ValidFromVersion", "Evidence_CommitSha", "Evidence_StartLine", "Evidence_EndLine")
                     VALUES ({Guid.NewGuid()}, {workspace.Value}, {repository.Value}, 'Issue', {Guid.NewGuid()}, 'RelatesToFile', 'File', {Guid.NewGuid()}, NULL,
                             'Candidate', 'Low', 'candidate-link/v1', 'linker/1', 0, 'link:section:@v1', 1, 1)
                     """,
                    Ct));
            }
        }
        finally
        {
            await DropDatabaseAsync(database);
        }
    }

    private DbContextOptions<AppDbContext> OptionsFor(string database) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = database }.ConnectionString)
            .Options;

    private async Task CreateDatabaseAsync(string database)
    {
        await using var admin = new NpgsqlConnection(postgres.ConnectionString);
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task DropDatabaseAsync(string database)
    {
        await using var admin = new NpgsqlConnection(postgres.ConnectionString);
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
