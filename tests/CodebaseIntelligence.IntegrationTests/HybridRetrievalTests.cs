using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class HybridRetrievalTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Qualified_identifier_prioritizes_exact_symbol()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var result = await host.ContextService.GetAsync(
            ws,
            new KnowledgeContextRequest(SemanticFixtures.CalculateFeeIdentifier, 4000, null, null, null, false),
            Ct);
        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.Contains(
            result.Value!.Facts,
            f => f.Title.Contains("CalculateFee", StringComparison.Ordinal)
                 && f.Strategies.Contains("exact"));

        var feeSymbol = await host.Db.Symbols.AsNoTracking()
            .Where(s => s.RepositoryId == repoId && s.Name == "CalculateFee")
            .Select(s => s.QualifiedName)
            .SingleAsync(Ct);
        Assert.Contains(result.Value.Facts, f => f.Title == feeSymbol);
    }

    [Fact]
    public async Task Natural_language_question_is_found_by_hybrid_but_missed_by_symbol_fts()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var andSearch = await host.Query.SearchSymbolsAsync(ws, SemanticFixtures.LatePaymentQuestion, new SymbolFilter(null, null, null), new PageRequest(null, null), Ct);
        Assert.Equal(ServiceOutcome.Ok, andSearch.Outcome);
        Assert.DoesNotContain(
            andSearch.Value!.Items,
            s => s.QualifiedName.Contains("LatePaymentPricing", StringComparison.Ordinal));

        var context = await host.ContextService.GetAsync(
            ws,
            new KnowledgeContextRequest(SemanticFixtures.LatePaymentQuestion, 4000, null, null, null, false),
            Ct);
        Assert.Equal(ServiceOutcome.Ok, context.Outcome);
        var top = context.Value!.Facts.Take(5).Select(f => f.Title).ToList();
        Assert.Contains(top, t => t.Contains("LatePaymentPricing", StringComparison.Ordinal) || t.Contains("LatePayment", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Kind_and_language_filters_match_symbol_kind_and_source_language()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var store = host.Scope.ServiceProvider.GetRequiredService<IChunkSearchStore>();
        const string query = "latepaymentpricing";

        var csharpClass = await store.SearchFtsAsync(ws, new ChunkScope(null, "Class", "CSharp"), query, 10, Ct);
        Assert.NotEmpty(csharpClass);
        Assert.Empty(await store.SearchFtsAsync(ws, new ChunkScope(null, "Class", "TypeScript"), query, 10, Ct));
        Assert.Empty(await store.SearchFtsAsync(ws, new ChunkScope(null, "Interface", null), query, 10, Ct));
    }

    [Fact]
    public async Task Graph_expansion_adds_related_symbols_with_depth_cap()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var retriever = host.Scope.ServiceProvider.GetRequiredService<CodebaseIntelligence.Retrieval.HybridRetriever>();
        var (hits, _) = await retriever.RetrieveAsync(
            ws,
            SemanticFixtures.CalculateFeeIdentifier,
            new ChunkScope(null, null, null),
            maxResults: 25,
            graphDepth: 2,
            Ct);

        Assert.Contains(hits, h => h.Strategies.Contains("graph"));
        Assert.All(hits.Where(h => h.Strategies.Contains("graph")), h =>
        {
            Assert.False(string.IsNullOrWhiteSpace(h.GraphRelation));
        });
        Assert.True(hits.Count <= RetrievalLimits.DefaultMaxResults);
    }
}
