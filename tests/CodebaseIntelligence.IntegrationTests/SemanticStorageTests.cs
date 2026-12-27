using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Knowledge.Chunking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class SemanticStorageTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nearest_neighbour_search_returns_closest_chunk_first()
    {
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        var (ws, repo) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, "https://example.invalid/s", Ct);
        await PublishEmptyVersion(host, ws, repo);
        var version = await host.Db.KnowledgeVersions.AsNoTracking().SingleAsync(v => v.RepositoryId == repo, Ct);

        var texts = new[] { "alpha widget factory", "beta zebra orchestra", "gamma widget orchestra" };
        var chunks = new List<SourceChunk>();
        var fileId = FileId.For(repo, "src/A.cs", 1);
        for (var i = 0; i < texts.Length; i++)
        {
            var chunkId = ChunkId.For(repo, ChunkKind.Symbol, $"sym:{i}", null, 0);
            chunks.Add(new SourceChunk
            {
                Id = chunkId,
                WorkspaceId = ws,
                RepositoryId = repo,
                Kind = ChunkKind.Symbol,
                FileId = fileId,
                Path = "src/A.cs",
                Language = "CSharp",
                PartIndex = 0,
                StartLine = i + 1,
                EndLine = i + 1,
                CommitSha = version.CommitSha,
                Text = texts[i],
                ContentHash = SymbolChunker.Hash(texts[i]),
                TokenEstimate = SymbolChunker.EstimateTokens(texts[i]),
                ValidFromVersion = version.Number,
                LastSeenVersion = version.Number,
            });
        }

        await host.IndexStore.UpsertChunksAsync(repo, version.Number, chunks, Ct);
        var vectors = await host.Embeddings.EmbedAsync(texts, Ct);
        var writes = chunks.Select((c, i) => new ChunkEmbeddingWrite(
            c.Id,
            ws,
            repo,
            c.ContentHash,
            host.Embeddings.Model,
            vectors[i])).ToList();
        await host.IndexStore.UpsertEmbeddingsAsync(writes, host.Embeddings.Dimension, host.Embeddings.Model, Ct);

        var queryVector = (await host.Embeddings.EmbedAsync(["gamma widget orchestra"], Ct))[0];
        var hits = await host.ChunkSearch.SearchVectorAsync(
            ws,
            new ChunkScope(null, null, null),
            queryVector,
            host.Embeddings.Model,
            RetrievalLimits.MinVectorSimilarity,
            3,
            Ct);

        Assert.NotEmpty(hits);
        Assert.Equal(chunks[2].Id, hits[0].Id);
    }

    [Fact]
    public async Task UpsertEmbeddings_rejects_wrong_dimension()
    {
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        var (ws, repo) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, "https://example.invalid/s", Ct);
        await PublishEmptyVersion(host, ws, repo);
        var chunkId = ChunkId.For(repo, ChunkKind.Symbol, "only", null, 0);
        var fileId = FileId.For(repo, "src/B.cs", 1);
        var version = await host.Db.KnowledgeVersions.AsNoTracking().SingleAsync(v => v.RepositoryId == repo, Ct);
        const string text = "solo chunk";
        await host.IndexStore.UpsertChunksAsync(
            repo,
            version.Number,
            [
                new SourceChunk
                {
                    Id = chunkId,
                    WorkspaceId = ws,
                    RepositoryId = repo,
                    Kind = ChunkKind.Symbol,
                    FileId = fileId,
                    Path = "src/B.cs",
                    Language = "CSharp",
                    PartIndex = 0,
                    StartLine = 1,
                    EndLine = 1,
                    CommitSha = version.CommitSha,
                    Text = text,
                    ContentHash = SymbolChunker.Hash(text),
                    TokenEstimate = 1,
                    ValidFromVersion = version.Number,
                    LastSeenVersion = version.Number,
                },
            ],
            Ct);

        var bad = new ChunkEmbeddingWrite(chunkId, ws, repo, SymbolChunker.Hash(text), host.Embeddings.Model, new float[10]);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            host.IndexStore.UpsertEmbeddingsAsync([bad], host.Embeddings.Dimension, host.Embeddings.Model, Ct));
        Assert.Contains("dimension", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await host.Db.ChunkEmbeddings.IgnoreQueryFilters().Where(e => e.ChunkId == chunkId).ToListAsync(Ct));
    }

    [Fact]
    public async Task Indexer_does_not_track_chunk_embeddings()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        Assert.False(host.Db.ChangeTracker.Entries<ChunkEmbedding>().Any());
        Assert.True(await host.Db.ChunkEmbeddings.IgnoreQueryFilters().AnyAsync(e => e.RepositoryId == repoId, Ct));
    }

    private static async Task PublishEmptyVersion(KnowledgeTestServices host, WorkspaceId ws, RepositoryId repo)
    {
        host.Db.KnowledgeVersions.Add(new KnowledgeVersion
        {
            Id = KnowledgeVersionId.New(),
            WorkspaceId = ws,
            RepositoryId = repo,
            Number = 1,
            CommitSha = new string('c', 40),
            Status = KnowledgeVersionStatus.Published,
            CreatedAt = DateTimeOffset.UtcNow,
            PublishedAt = DateTimeOffset.UtcNow,
        });
        await host.Db.SaveChangesAsync(Ct);
    }
}
