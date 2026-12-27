using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Knowledge.Chunking;
using CodebaseIntelligence.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class SemanticIsolationTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Retrieval_for_workspace_A_never_returns_workspace_B_chunks()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (wsA, repoA) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        var (wsB, repoB) = await SeedSecondWorkspaceAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, wsA, repoA, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        await SeedForeignCorpusAsync(host, wsB, repoB, Ct);

        var retriever = host.Scope.ServiceProvider.GetRequiredService<HybridRetriever>();
        var (hits, _) = await retriever.RetrieveAsync(
            wsA,
            SemanticFixtures.LatePaymentQuestion,
            new ChunkScope(null, null, null),
            maxResults: 20,
            graphDepth: RetrievalLimits.DefaultGraphDepth,
            Ct);
        Assert.All(hits, h => Assert.Equal(repoA, ResolveRepositoryId(host.Db, h)));

        var context = await host.ContextService.GetAsync(
            wsA,
            new KnowledgeContextRequest(SemanticFixtures.LatePaymentQuestion, 2000, null, null, null, true),
            Ct);
        Assert.Equal(ServiceOutcome.Ok, context.Outcome);
        Assert.DoesNotContain(context.Value!.Inferred, i => i.Summary.Contains("foreign-workspace", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Repository_filter_outside_workspace_returns_not_found()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (wsA, repoA) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        var (wsB, _) = await SeedSecondWorkspaceAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, wsA, repoA, sha, Ct);

        var result = await host.ContextService.GetAsync(
            wsB,
            new KnowledgeContextRequest("fee", null, repoA, null, null, false),
            Ct);
        Assert.Equal(ServiceOutcome.NotFound, result.Outcome);
    }

    private static async Task<(WorkspaceId WorkspaceId, RepositoryId RepositoryId)> SeedSecondWorkspaceAsync(
        KnowledgeTestServices host,
        string location,
        CancellationToken ct)
    {
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-b-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws.Id,
            Name = "foreign",
            Location = location,
            DefaultBranch = GitFixtureRepo.DefaultBranch,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.AddRange(ws, repo);
        await host.Db.SaveChangesAsync(ct);
        return (ws.Id, repo.Id);
    }

    private static async Task SeedForeignCorpusAsync(KnowledgeTestServices host, WorkspaceId ws, RepositoryId repo, CancellationToken ct)
    {
        host.Db.KnowledgeVersions.Add(new KnowledgeVersion
        {
            Id = KnowledgeVersionId.New(),
            WorkspaceId = ws,
            RepositoryId = repo,
            Number = 1,
            CommitSha = new string('f', 40),
            Status = KnowledgeVersionStatus.Published,
            CreatedAt = DateTimeOffset.UtcNow,
            PublishedAt = DateTimeOffset.UtcNow,
        });
        await host.Db.SaveChangesAsync(ct);
        var version = await host.Db.KnowledgeVersions.IgnoreQueryFilters().AsNoTracking().SingleAsync(v => v.RepositoryId == repo, ct);
        var fileId = FileId.For(repo, "src/Foreign.cs", 1);
        var chunks = new List<SourceChunk>();
        var texts = new List<string>();
        for (var i = 0; i < 50; i++)
        {
            var text = $"foreign-workspace decoy {i:000} unrelated metrics dashboards";
            texts.Add(text);
            chunks.Add(MakeChunk(ws, repo, version, fileId, $"d{i}", text, i + 1));
        }

        const string topical = "Late payment pricing penalties for overdue billing invoices are handled here.";
        texts.Add(topical);
        chunks.Add(MakeChunk(ws, repo, version, fileId, "topical", topical, 51));

        await host.IndexStore.UpsertChunksAsync(repo, version.Number, chunks, ct);
        var vectors = await host.Embeddings.EmbedAsync(texts, ct);
        var writes = chunks.Select((c, i) => new ChunkEmbeddingWrite(
            c.Id,
            ws,
            repo,
            c.ContentHash,
            host.Embeddings.Model,
            vectors[i])).ToList();
        await host.IndexStore.UpsertEmbeddingsAsync(writes, host.Embeddings.Dimension, host.Embeddings.Model, ct);

        host.Db.AiInterpretations.Add(new AiInterpretation
        {
            Id = InterpretationId.For(repo.ToString(), "foreign", "1", SymbolChunker.Hash("foreign")),
            WorkspaceId = ws,
            RepositoryId = repo,
            SubjectKind = InterpretationSubjectKind.Repository,
            Origin = Origin.AiInferred,
            Model = "test",
            PromptId = "foreign",
            PromptVersion = "1",
            InputHash = SymbolChunker.Hash("foreign"),
            Summary = "foreign-workspace repository summary",
            DetailsJson = "{}",
            Evidence = [],
            KnowledgeVersion = version.Number,
            CommitSha = version.CommitSha,
            Status = InterpretationStatus.Proposed,
            GeneratedAt = DateTimeOffset.UtcNow,
        });
        await host.Db.SaveChangesAsync(ct);
    }

    private static SourceChunk MakeChunk(
        WorkspaceId ws,
        RepositoryId repo,
        KnowledgeVersion version,
        FileId fileId,
        string key,
        string text,
        int line) =>
        new()
        {
            Id = ChunkId.For(repo, ChunkKind.Symbol, key, null, 0),
            WorkspaceId = ws,
            RepositoryId = repo,
            Kind = ChunkKind.Symbol,
            FileId = fileId,
            Path = "src/Foreign.cs",
            Language = "CSharp",
            PartIndex = 0,
            StartLine = line,
            EndLine = line,
            CommitSha = version.CommitSha,
            Text = text,
            ContentHash = SymbolChunker.Hash(text),
            TokenEstimate = SymbolChunker.EstimateTokens(text),
            ValidFromVersion = version.Number,
            LastSeenVersion = version.Number,
        };

    private static RepositoryId ResolveRepositoryId(AppDbContext db, FusedHit hit)
    {
        if (hit.ChunkId is { } chunkId)
        {
            return db.SourceChunks.IgnoreQueryFilters().Where(c => c.Id == chunkId).Select(c => c.RepositoryId).Single();
        }

        return db.Symbols.IgnoreQueryFilters().Where(s => s.Id == hit.SymbolId).Select(s => s.RepositoryId).Single();
    }
}
