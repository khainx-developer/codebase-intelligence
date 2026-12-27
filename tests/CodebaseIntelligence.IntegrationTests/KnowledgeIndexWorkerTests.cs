using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class KnowledgeIndexWorkerTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Worker_cycle_indexes_once_then_becomes_idle()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);

        var pending = await host.IndexStore.FindRepositoriesNeedingIndexAsync(Ct);
        Assert.Contains(pending, r => r.RepositoryId == repoId);

        await SimulateWorkerPassAsync(host, Ct);
        Assert.Empty(await host.IndexStore.FindRepositoriesNeedingIndexAsync(Ct));
        Assert.True(await host.Db.SourceChunks.IgnoreQueryFilters().AnyAsync(c => c.RepositoryId == repoId, Ct));
    }

    [Fact]
    public async Task Embedding_outage_does_not_fail_the_run_and_a_later_backfill_writes_vectors()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        var failing = new FailingThenRealEmbeddingProvider(new HashingEmbeddingProvider());
        await using var host = KnowledgeTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            services =>
            {
                services.RemoveAll<IEmbeddingProvider>();
                services.AddSingleton<IEmbeddingProvider>(failing);
            });
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        Assert.Equal(IngestionJobStatus.Succeeded, await JobStatusAsync(host, repoId));

        await SimulateWorkerPassAsync(host, Ct);
        Assert.True(await host.Db.SourceChunks.IgnoreQueryFilters().AnyAsync(c => c.RepositoryId == repoId, Ct));
        Assert.False(
            await host.Db.ChunkEmbeddings.IgnoreQueryFilters().AnyAsync(e => e.RepositoryId == repoId, Ct));
        Assert.Contains(repoId, await host.IndexStore.FindRepositoriesNeedingEmbeddingAsync(failing.Model, Ct));

        failing.AllowReal = true;
        await host.Scope.ServiceProvider.GetRequiredService<ChunkEmbeddingService>().EmbedMissingAsync(repoId, Ct);

        Assert.True(
            await host.Db.ChunkEmbeddings.IgnoreQueryFilters().AnyAsync(e => e.RepositoryId == repoId, Ct));
    }

    private static async Task SimulateWorkerPassAsync(KnowledgeTestServices host, CancellationToken ct)
    {
        var repos = await host.IndexStore.FindRepositoriesNeedingIndexAsync(ct);
        foreach (var repo in repos)
        {
            await host.Indexer.IndexRepositoryAsync(repo, ct);
        }
    }

    private static async Task<IngestionJobStatus> JobStatusAsync(KnowledgeTestServices host, RepositoryId repoId)
    {
        var job = await host.Db.IngestionJobs.AsNoTracking()
            .Where(j => j.RepositoryId == repoId)
            .OrderByDescending(j => j.CreatedAt)
            .FirstAsync(Ct);
        return job.Status;
    }

    private sealed class FailingThenRealEmbeddingProvider(IEmbeddingProvider inner) : IEmbeddingProvider
    {
        public bool AllowReal { get; set; }

        public string Model => inner.Model;
        public int Dimension => inner.Dimension;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) =>
            AllowReal ? inner.EmbedAsync(texts, ct) : throw new EmbeddingUnavailableException("simulated outage");
    }
}
