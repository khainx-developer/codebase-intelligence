using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(IngestionPipelineTestSequence.Name)]
public sealed class IngestionAnalysisTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Same_commit_twice_yields_identical_symbol_rows()
    {
        using var fixture = new Support.GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await SeedAsync(host, fixture.Path);
        await RunSuccess(host, ws, repoId, sha);
        await AssertNoActiveJobAsync(host, repoId);

        var before = await host.Db.Symbols.AsNoTracking()
            .Where(s => s.RepositoryId == repoId && s.ValidToVersion == null)
            .OrderBy(s => s.Id)
            .ToListAsync(Ct);

        await RunSuccess(host, ws, repoId, sha);

        var after = await host.Db.Symbols.AsNoTracking()
            .Where(s => s.RepositoryId == repoId && s.ValidToVersion == null)
            .OrderBy(s => s.Id)
            .ToListAsync(Ct);

        Assert.Equal(before.Count, after.Count);
        Assert.Equal(before.Select(s => s.Id), after.Select(s => s.Id));
    }

    [Fact]
    public async Task Incremental_commit_updates_symbols_and_closes_removed()
    {
        using var fixture = new Support.GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha1 = fixture.Commit("v1");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await SeedAsync(host, fixture.Path);
        await RunSuccess(host, ws, repoId, sha1);
        await AssertNoActiveJobAsync(host, repoId);
        var count1 = await host.Db.Symbols.CountAsync(s => s.RepositoryId == repoId && s.ValidToVersion == null, Ct);

        fixture.Write("Customer.cs", "class CustomerOnly { }");
        var sha2 = fixture.Commit("v2");

        await RunSuccess(host, ws, repoId, sha2);
        Assert.True(count1 > 0);
        Assert.True(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repoId && s.ValidToVersion != null, Ct));
        Assert.True(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repoId && s.ValidToVersion == null, Ct));
    }

    [Fact]
    public async Task Indexed_commit_without_symbols_triggers_reanalysis()
    {
        using var fixture = new Support.GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await SeedAsync(host, fixture.Path);
        await RunSuccess(host, ws, repoId, sha);

        await host.Db.Relationships.Where(r => r.RepositoryId == repoId).ExecuteDeleteAsync(Ct);
        await host.Db.Symbols.Where(s => s.RepositoryId == repoId).ExecuteDeleteAsync(Ct);
        Assert.False(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repoId, Ct));
        await AssertNoActiveJobAsync(host, repoId);

        await RunSuccess(host, ws, repoId, sha);

        Assert.True(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repoId && s.ValidToVersion == null, Ct));
    }

    [Fact]
    public async Task Checkout_failure_during_analysis_leaves_no_published_symbols()
    {
        using var fixture = new Support.GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path, maxAttempts: 1);
        var (ws, repoId) = await SeedAsync(host, fixture.Path);
        await Enqueue(host, ws, repoId, sha);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct);

        host.Git.TransientExceptionOnCheckout = new IOException("simulated checkout failure");
        await host.Pipeline.RunAsync(claimed!, Ct);

        Assert.False(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repoId, Ct));
        Assert.False(
            await host.Db.KnowledgeVersions.AnyAsync(
                v => v.RepositoryId == repoId && v.Status == KnowledgeVersionStatus.Published,
                Ct));
    }

    private static async Task RunSuccess(
        Support.IngestionTestServices host,
        WorkspaceId ws,
        RepositoryId repoId,
        string sha)
    {
        await AssertNoActiveJobAsync(host, repoId);
        await Enqueue(host, ws, repoId, sha);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        Assert.NotNull(claimed);
        await host.Pipeline.RunAsync(claimed, Ct);
        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed.JobId, Ct);
        Assert.True(job.Status == IngestionJobStatus.Succeeded, $"job status {job.Status}, error: {job.Error}");
    }

    private static async Task AssertNoActiveJobAsync(Support.IngestionTestServices host, RepositoryId repoId)
    {
        var hasActive = await host.Db.IngestionJobs.AnyAsync(
            j => j.RepositoryId == repoId
                 && (j.Status == IngestionJobStatus.Queued || j.Status == IngestionJobStatus.Running),
            Ct);
        Assert.False(hasActive);
    }

    private static async Task Enqueue(Support.IngestionTestServices host, WorkspaceId ws, RepositoryId repoId, string sha)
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
