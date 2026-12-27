using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class EmbeddingBackfillTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ChunkEmbeddingService Service(KnowledgeTestServices host, FlakyEmbeddingProvider provider, int batchSize) =>
        new(
            host.IndexStore,
            provider,
            Options.Create(new EmbeddingOptions { Tei = new TeiEmbeddingOptions { BatchSize = batchSize, Model = provider.Model } }),
            NullLogger<ChunkEmbeddingService>.Instance);

    private static async Task<(KnowledgeTestServices Host, WorkspaceId Ws, RepositoryId Repo, FlakyEmbeddingProvider Provider)> IndexedAsync(
        PostgresFixture postgres,
        GitFixtureRepo fixture,
        bool providerDown)
    {
        var provider = new FlakyEmbeddingProvider { Down = providerDown };
        var host = KnowledgeTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            services =>
            {
                services.RemoveAll<IEmbeddingProvider>();
                services.AddSingleton<IEmbeddingProvider>(provider);
            });
        var sha = fixture.Commit("init");
        var (ws, repo) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repo, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        return (host, ws, repo, provider);
    }

    [Fact]
    public async Task Indexer_survives_an_outage_and_the_backfill_writes_the_vectors_later()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, _, repo, provider) = await IndexedAsync(postgres, fixture, providerDown: true);
        await using var _ = host;

        var chunkCount = await host.Db.SourceChunks.IgnoreQueryFilters().CountAsync(c => c.RepositoryId == repo, Ct);
        Assert.True(chunkCount > 0);
        Assert.Equal(0, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.RepositoryId == repo, Ct));
        Assert.Contains(repo, await host.IndexStore.FindRepositoriesNeedingEmbeddingAsync(provider.Model, Ct));

        provider.Down = false;
        var written = await Service(host, provider, 64).EmbedMissingAsync(repo, Ct);

        Assert.True(written > 0);
        Assert.Equal(written, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.RepositoryId == repo, Ct));
        Assert.DoesNotContain(repo, await host.IndexStore.FindRepositoriesNeedingEmbeddingAsync(provider.Model, Ct));
    }

    [Fact]
    public async Task Interrupted_run_resumes_with_one_vector_per_chunk()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, _, repo, provider) = await IndexedAsync(postgres, fixture, providerDown: true);
        await using var _ = host;
        var pending = await host.IndexStore.FindChunksNeedingEmbeddingAsync(repo, provider.Model, Ct);
        Assert.True(pending.Count >= 6, "The fixture must yield enough chunks for three batches.");
        var batchSize = pending.Count / 3;

        provider.Down = false;
        provider.FailOnCall = provider.Calls + 2;
        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() => Service(host, provider, batchSize).EmbedMissingAsync(repo, Ct));
        Assert.Equal(batchSize, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.RepositoryId == repo, Ct));

        provider.FailOnCall = null;
        var callsBefore = provider.Calls;
        var written = await Service(host, provider, batchSize).EmbedMissingAsync(repo, Ct);

        Assert.Equal(pending.Count - batchSize, written);
        Assert.True(provider.Calls > callsBefore);
        var rows = await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.RepositoryId == repo).Select(e => new { e.ChunkId, e.Model }).ToListAsync(Ct);
        Assert.Equal(pending.Count, rows.Count);
        Assert.Equal(rows.Count, rows.Select(r => r.ChunkId).Distinct().Count());
        Assert.All(rows, r => Assert.Equal(provider.Model, r.Model));
    }

    [Fact]
    public async Task Backfill_embeds_missing_and_upgrades_other_model_vectors_without_a_new_commit_or_version()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, _, repo, provider) = await IndexedAsync(postgres, fixture, providerDown: false);
        await using var _ = host;
        var all = await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.RepositoryId == repo).Select(e => e.ChunkId).ToListAsync(Ct);
        Assert.True(all.Count >= 3);
        var missing = all.Take(all.Count / 3).ToList();
        var other = all.Skip(missing.Count).Take(all.Count / 3).ToList();
        Assert.NotEmpty(missing);
        Assert.NotEmpty(other);
        await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => missing.Contains(e.ChunkId)).ExecuteDeleteAsync(Ct);
        await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => other.Contains(e.ChunkId)).ExecuteUpdateAsync(s => s.SetProperty(e => e.Model, "old"), Ct);
        var versionsBefore = await host.Db.KnowledgeVersions.IgnoreQueryFilters().Where(v => v.RepositoryId == repo).Select(v => v.Number).ToListAsync(Ct);
        var jobsBefore = await host.Db.IngestionJobs.IgnoreQueryFilters().CountAsync(j => j.RepositoryId == repo, Ct);

        var service = Service(host, provider, 64);
        var first = await service.EmbedMissingAsync(repo, Ct);
        var second = await service.EmbedMissingAsync(repo, Ct);

        // The provider is the configured model, so it replaces the "old" vectors and fills the missing ones.
        Assert.Equal(missing.Count + other.Count, first);
        Assert.Equal(0, second);
        Assert.Equal(all.Count, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.RepositoryId == repo && e.Model == provider.Model, Ct));
        Assert.Equal(0, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.RepositoryId == repo && e.Model == "old", Ct));
        Assert.Equal(versionsBefore, await host.Db.KnowledgeVersions.IgnoreQueryFilters().Where(v => v.RepositoryId == repo).Select(v => v.Number).ToListAsync(Ct));
        Assert.Equal(jobsBefore, await host.Db.IngestionJobs.IgnoreQueryFilters().CountAsync(j => j.RepositoryId == repo, Ct));
    }

    private const string Bge = "BAAI/bge-small-en-v1.5";
    private const string Hashing = "hashing-v1";

    private static async Task<(KnowledgeTestServices Host, ChunkEmbeddingWrite Template, int Dimension)> SingleChunkAsync(PostgresFixture postgres, GitFixtureRepo fixture)
    {
        var (host, ws, repo, provider) = await IndexedAsync(postgres, fixture, providerDown: false);
        var row = await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.RepositoryId == repo).Select(e => new { e.ChunkId, e.ContentHash }).FirstAsync(Ct);
        await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.ChunkId == row.ChunkId).ExecuteDeleteAsync(Ct);
        var vector = new float[provider.Dimension];
        return (host, new ChunkEmbeddingWrite(row.ChunkId, ws, repo, row.ContentHash, Bge, vector), provider.Dimension);
    }

    private static float[] Unit(int dimension, int axis)
    {
        var v = new float[dimension];
        v[axis] = 1f;
        return v;
    }

    private static async Task<(string Model, string Embedding)> RowAsync(KnowledgeTestServices host, ChunkId id)
    {
        var model = await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.ChunkId == id).Select(e => e.Model).SingleAsync(Ct);
        // The pgvector column cannot be read as a string through EF, so cast it in SQL.
        var vector = await host.Db.Database
            .SqlQuery<string>($"""SELECT "Embedding"::text AS "Value" FROM chunk_embeddings WHERE "ChunkId" = {id.Value}""")
            .SingleAsync(Ct);
        return (model, vector);
    }

    [Fact]
    public async Task A_writer_that_is_not_the_configured_model_cannot_overwrite_an_existing_row_and_the_skip_is_reported()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, template, dimension) = await SingleChunkAsync(postgres, fixture);
        await using var _ = host;
        var bgeRow = template with { Model = Bge, Vector = Unit(dimension, 0) };
        Assert.Equal(0, await host.IndexStore.UpsertEmbeddingsAsync([bgeRow], dimension, Bge, Ct));
        var before = await RowAsync(host, template.ChunkId);

        var skipped = await host.IndexStore.UpsertEmbeddingsAsync([template with { Model = Hashing, Vector = Unit(dimension, 1) }], dimension, Bge, Ct);

        Assert.Equal(1, skipped);
        Assert.Equal(before, await RowAsync(host, template.ChunkId));
        Assert.Equal(Bge, before.Model);
    }

    [Fact]
    public async Task A_configured_model_writer_replaces_an_existing_row_of_another_model()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, template, dimension) = await SingleChunkAsync(postgres, fixture);
        await using var _ = host;
        Assert.Equal(0, await host.IndexStore.UpsertEmbeddingsAsync([template with { Model = Hashing, Vector = Unit(dimension, 1) }], dimension, Hashing, Ct));
        var hashingRow = await RowAsync(host, template.ChunkId);

        var skipped = await host.IndexStore.UpsertEmbeddingsAsync([template with { Model = Bge, Vector = Unit(dimension, 0) }], dimension, Bge, Ct);

        Assert.Equal(0, skipped);
        var after = await RowAsync(host, template.ChunkId);
        Assert.Equal(Bge, after.Model);
        Assert.NotEqual(hashingRow.Embedding, after.Embedding);
        Assert.Equal(1, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.ChunkId == template.ChunkId, Ct));
    }

    [Fact]
    public async Task A_configured_model_writer_fills_a_missing_row_and_repeating_the_write_is_idempotent()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, template, dimension) = await SingleChunkAsync(postgres, fixture);
        await using var _ = host;
        var write = template with { Model = Bge, Vector = Unit(dimension, 0) };
        Assert.Equal(0, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.ChunkId == template.ChunkId, Ct));

        Assert.Equal(0, await host.IndexStore.UpsertEmbeddingsAsync([write], dimension, Bge, Ct));
        var first = await RowAsync(host, template.ChunkId);
        Assert.Equal(0, await host.IndexStore.UpsertEmbeddingsAsync([write], dimension, Bge, Ct));

        Assert.Equal(Bge, first.Model);
        Assert.Equal(first, await RowAsync(host, template.ChunkId));
        Assert.Equal(1, await host.Db.ChunkEmbeddings.IgnoreQueryFilters().CountAsync(e => e.ChunkId == template.ChunkId, Ct));
    }

    [Fact]
    public async Task Repositories_without_open_chunks_are_not_selected_for_embedding()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, _, withChunks, provider) = await IndexedAsync(postgres, fixture, providerDown: true);
        await using var _ = host;
        using var emptyFixture = new GitFixtureRepo();
        var (_, empty) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, emptyFixture.Path, Ct);

        Assert.Equal(0, await host.Db.SourceChunks.IgnoreQueryFilters().CountAsync(c => c.RepositoryId == empty, Ct));
        var repos = await host.IndexStore.FindRepositoriesNeedingEmbeddingAsync(provider.Model, Ct);

        Assert.Contains(withChunks, repos);
        Assert.DoesNotContain(empty, repos);
    }

    [Fact]
    public async Task Chunks_with_whitespace_only_text_are_not_selected_for_embedding()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var (host, _, repo, provider) = await IndexedAsync(postgres, fixture, providerDown: true);
        await using var _ = host;
        await host.Db.SourceChunks.IgnoreQueryFilters().Where(c => c.RepositoryId == repo)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Text, "  \n\t "), Ct);
        Assert.NotEqual(0, await host.Db.SourceChunks.IgnoreQueryFilters().CountAsync(c => c.RepositoryId == repo && c.ValidToVersion == null, Ct));

        Assert.DoesNotContain(repo, await host.IndexStore.FindRepositoriesNeedingEmbeddingAsync(provider.Model, Ct));
        Assert.Empty(await host.IndexStore.FindChunksNeedingEmbeddingAsync(repo, provider.Model, Ct));
    }

    [Fact]
    public async Task Chunk_reads_never_cross_repositories_or_workspaces()
    {
        using var fixtureA = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixtureA);
        var (hostA, wsA, repoA, providerA) = await IndexedAsync(postgres, fixtureA, providerDown: true);
        await using var _a = hostA;
        using var fixtureB = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixtureB);
        var (hostB, wsB, repoB, _) = await IndexedAsync(postgres, fixtureB, providerDown: true);
        await using var _b = hostB;

        var idsA = await hostA.IndexStore.FindChunksNeedingEmbeddingAsync(repoA, providerA.Model, Ct);
        var idsB = await hostA.IndexStore.FindChunksNeedingEmbeddingAsync(repoB, providerA.Model, Ct);
        Assert.NotEmpty(idsA);
        Assert.NotEmpty(idsB);
        Assert.Empty(idsA.Intersect(idsB));

        var crossRead = await hostA.IndexStore.GetChunksForEmbeddingAsync(repoA, idsB, Ct);
        Assert.Empty(crossRead);
        var own = await hostA.IndexStore.GetChunksForEmbeddingAsync(repoA, idsA, Ct);
        Assert.All(own, c =>
        {
            Assert.Equal(wsA, c.WorkspaceId);
            Assert.Equal(repoA, c.RepositoryId);
        });
        Assert.NotEqual(wsA, wsB);
        var repos = await hostA.IndexStore.FindRepositoriesNeedingEmbeddingAsync(providerA.Model, Ct);
        Assert.Contains(repoA, repos);
        Assert.Contains(repoB, repos);
    }
}
