using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Ingestion;

[Collection(IngestionPipelineTestSequence.Name)]
public sealed class IngestionStoreLinkRegressionTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Code_reindex_does_not_close_SourceLink_rows_of_the_repository()
    {
        using var fixture = new Support.GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha1 = fixture.Commit("v1");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await SeedAsync(host, fixture.Path);
        await RunSuccessAsync(host, ws, repoId, sha1);

        // A link row carries RepositoryId but is never part of a code extraction, so the code re-index must leave it open.
        var linkId = new RelationshipId(Guid.NewGuid());
        host.Db.Relationships.Add(new Relationship
        {
            Id = linkId,
            WorkspaceId = ws,
            RepositoryId = repoId,
            SourceKind = EntityKind.Document,
            SourceId = DocumentId.For(ws, repoId, "docs/a.md").Value,
            Type = RelationshipType.MentionsIssue,
            TargetExternalKey = "PAY-1",
            Origin = Origin.SourceLink,
            Confidence = Confidence.High,
            Evidence = new SourceEvidence(null, "link:document:@v1", 1, 1),
            LinkEvidence = new LinkEvidence(repoId.ToString(), EntityKind.Document, "docs/a.md", 1, null, 1, 1, "PAY-1"),
            ExtractionMethod = "explicit-link/v1",
            AnalyzerVersion = "linker/1",
            ValidFromVersion = 0,
        });
        await host.Db.SaveChangesAsync(Ct);

        fixture.Write("Customer.cs", "class CustomerOnly { }");
        var sha2 = fixture.Commit("v2");
        await RunSuccessAsync(host, ws, repoId, sha2);

        // The re-index really did close code relationships, so the assertion below is not vacuous.
        Assert.True(
            await host.Db.Relationships.AnyAsync(
                r => r.RepositoryId == repoId && r.Origin != Origin.SourceLink && r.ValidToVersion != null,
                Ct));

        var link = await host.Db.Relationships.AsNoTracking().SingleAsync(r => r.Id == linkId, Ct);
        Assert.Null(link.ValidToVersion);
    }

    private static async Task RunSuccessAsync(Support.IngestionTestServices host, WorkspaceId ws, RepositoryId repoId, string sha)
    {
        host.Db.IngestionJobs.Add(new IngestionJob
        {
            Id = IngestionJobId.New(),
            WorkspaceId = ws,
            RepositoryId = repoId,
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Queued,
            TargetCommitSha = sha,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });
        await host.Db.SaveChangesAsync(Ct);

        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        Assert.NotNull(claimed);
        await host.Pipeline.RunAsync(claimed, Ct);
        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed.JobId, Ct);
        Assert.True(job.Status == IngestionJobStatus.Succeeded, $"job status {job.Status}, error: {job.Error}");
    }

    private static async Task<(WorkspaceId, RepositoryId)> SeedAsync(Support.IngestionTestServices host, string location)
    {
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.Add(ws);
        host.CurrentWorkspace.WorkspaceId = ws.Id;
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws.Id,
            Name = "r",
            Location = location,
            DefaultBranch = Support.GitFixtureRepo.DefaultBranch,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.Add(repo);
        await host.Db.SaveChangesAsync(Ct);
        return (ws.Id, repo.Id);
    }
}
