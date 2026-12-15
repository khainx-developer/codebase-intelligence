using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class ChunkIndexingTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_index_runs_on_same_version_keep_stable_chunk_rows()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var first = await host.Db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repoId && c.ValidToVersion == null)
            .CountAsync(Ct);
        Assert.True(first > 0);

        await host.IndexPendingRepositoriesAsync(Ct);
        var second = await host.Db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repoId && c.ValidToVersion == null)
            .CountAsync(Ct);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Reindexing_unchanged_chunks_makes_no_embedding_calls()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha1 = fixture.Commit("v1");
        var counter = new CountingEmbeddingProvider(new HashingEmbeddingProvider());
        await using var host = KnowledgeTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            services => services.AddSingleton<IEmbeddingProvider>(counter));
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha1, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        var callsAfterFirstIndex = counter.TextsEmbedded;
        Assert.True(callsAfterFirstIndex > 0);

        fixture.Write("notes.txt", "a new file with no code symbols or markdown headings");
        var sha2 = fixture.Commit("v2 adds a non-indexed file");
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha2, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        Assert.Equal(callsAfterFirstIndex, counter.TextsEmbedded);
    }

    private sealed class CountingEmbeddingProvider(IEmbeddingProvider inner) : IEmbeddingProvider
    {
        public string Model => inner.Model;
        public int Dimension => inner.Dimension;
        public int TextsEmbedded { get; private set; }

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
        {
            TextsEmbedded += texts.Count;
            return await inner.EmbedAsync(texts, ct);
        }
    }

    [Fact]
    public async Task Changed_symbol_chunk_takes_the_commit_sha_it_was_indexed_at()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha1 = fixture.Commit("v1");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha1, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        fixture.Write(
            "LatePaymentPricing.cs",
            """
            namespace Payments;
            // an added header comment shifts every line of the class down
            public static class LatePaymentPricing {
              public static void ApplyLatePaymentPenalty() {
              }
            }
            """);
        var sha2 = fixture.Commit("v2 shifts lines");
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha2, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var shas = await host.Db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repoId && c.Path == "LatePaymentPricing.cs" && c.ValidToVersion == null)
            .Select(c => c.CommitSha)
            .ToListAsync(Ct);
        Assert.NotEmpty(shas);
        Assert.All(shas, sha => Assert.Equal(sha2, sha));
    }

    [Fact]
    public async Task Changed_file_updates_chunk_and_embedding_without_stale_row()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha1 = fixture.Commit("v1");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha1, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var before = await LatePaymentChunkHashAsync(host, repoId, Ct);

        fixture.Write(
            "LatePaymentPricing.cs",
            """
            namespace Payments;
            public static class LatePaymentPricing {
              public static void ApplyLatePaymentPenalty() {
                // revised late payment pricing logic for overdue invoices
              }
            }
            """);
        var sha2 = fixture.Commit("v2");
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha2, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var afterHash = await LatePaymentChunkHashAsync(host, repoId, Ct);
        Assert.NotEqual(before, afterHash);
        Assert.False(
            await host.Db.SourceChunks.IgnoreQueryFilters()
                .AnyAsync(c => c.RepositoryId == repoId && c.Path == "LatePaymentPricing.cs" && c.ValidToVersion != null, Ct));
        var afterChunkId = await LatePaymentChunkIdAsync(host, repoId, Ct);
        Assert.True(
            await host.Db.ChunkEmbeddings.IgnoreQueryFilters()
                .AnyAsync(
                    e => e.ChunkId == afterChunkId
                         && e.ContentHash == afterHash,
                    Ct));
    }

    [Fact]
    public async Task Removed_symbol_closes_its_chunk()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha1 = fixture.Commit("v1");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha1, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        fixture.Write("LatePaymentPricing.cs", string.Empty);
        var sha2 = fixture.Commit("v2");
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha2, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        Assert.False(
            await host.Db.SourceChunks.IgnoreQueryFilters()
                .AnyAsync(
                    c => c.RepositoryId == repoId
                         && c.Path == "LatePaymentPricing.cs"
                         && c.ValidToVersion == null,
                    Ct));
        Assert.True(
            await host.Db.SourceChunks.IgnoreQueryFilters()
                .AnyAsync(
                    c => c.RepositoryId == repoId
                         && c.Path == "LatePaymentPricing.cs"
                         && c.ValidToVersion != null,
                    Ct));
    }

    [Fact]
    public async Task Symbol_removed_then_restored_reopens_its_chunk_without_duplicate_key()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha1 = fixture.Commit("v1");
        var counter = new CountingEmbeddingProvider(new HashingEmbeddingProvider());
        await using var host = KnowledgeTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            services => services.AddSingleton<IEmbeddingProvider>(counter));
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha1, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        var originalRows = await LatePaymentRowsAsync(host, repoId, Ct);
        var originalIds = originalRows.Select(c => c.Id).ToHashSet();
        Assert.NotEmpty(originalIds);

        fixture.Write("LatePaymentPricing.cs", string.Empty);
        var sha2 = fixture.Commit("v2 removes the symbol");
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha2, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        Assert.False(
            (await LatePaymentRowsAsync(host, repoId, Ct)).Any(c => c.ValidToVersion == null),
            "removing the symbol should close every chunk for it before the restore");

        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha3 = fixture.Commit("v3 restores the symbol");
        var callsBeforeRestore = counter.TextsEmbedded;
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha3, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        var restoredVersion = await host.Db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(kv => kv.RepositoryId == repoId && kv.CommitSha == sha3 && kv.Status == KnowledgeVersionStatus.Published)
            .Select(kv => kv.Number)
            .SingleAsync(Ct);

        var rowsAfterRestore = await LatePaymentRowsAsync(host, repoId, Ct);
        var open = rowsAfterRestore.Where(c => c.ValidToVersion == null).ToList();
        Assert.Equal(originalRows.Count, rowsAfterRestore.Count);
        Assert.True(originalIds.SetEquals(open.Select(c => c.Id)), "restore should reopen the original chunk ids");
        Assert.All(open, c =>
        {
            Assert.Equal(sha3, c.CommitSha);
            Assert.Equal(restoredVersion, c.ValidFromVersion);
            Assert.Equal(restoredVersion, c.LastSeenVersion);
        });
        Assert.Equal(callsBeforeRestore, counter.TextsEmbedded);
    }

    private static async Task<List<SourceChunk>> LatePaymentRowsAsync(
        KnowledgeTestServices host,
        RepositoryId repoId,
        CancellationToken ct) =>
        await host.Db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repoId && c.Path == "LatePaymentPricing.cs")
            .ToListAsync(ct);

    private static async Task<string> LatePaymentChunkHashAsync(KnowledgeTestServices host, RepositoryId repoId, CancellationToken ct)
    {
        var chunk = await FindLatePaymentChunkAsync(host, repoId, ct);
        return chunk.ContentHash;
    }

    private static async Task<ChunkId> LatePaymentChunkIdAsync(KnowledgeTestServices host, RepositoryId repoId, CancellationToken ct)
    {
        var chunk = await FindLatePaymentChunkAsync(host, repoId, ct);
        return chunk.Id;
    }

    private static async Task<SourceChunk> FindLatePaymentChunkAsync(
        KnowledgeTestServices host,
        RepositoryId repoId,
        CancellationToken ct)
    {
        var chunks = await host.Db.SourceChunks.IgnoreQueryFilters()
            .Where(c => c.RepositoryId == repoId && c.Path == "LatePaymentPricing.cs" && c.ValidToVersion == null)
            .ToListAsync(ct);
        return chunks.Single(c => c.Text.Contains("class LatePaymentPricing", StringComparison.Ordinal));
    }
}
