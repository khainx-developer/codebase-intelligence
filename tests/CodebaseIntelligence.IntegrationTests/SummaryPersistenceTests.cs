using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class SummaryPersistenceTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Indexing_persists_summaries_without_touching_deterministic_tables()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);

        var symbolsBefore = await SnapshotSymbols(host, repoId);
        var relationshipsBefore = await host.Db.Relationships.AsNoTracking().Where(r => r.RepositoryId == repoId).CountAsync(Ct);
        var filesBefore = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repoId).CountAsync(Ct);

        await host.IndexPendingRepositoriesAsync(Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var symbolsAfter = await SnapshotSymbols(host, repoId);
        Assert.Equal(symbolsBefore, symbolsAfter);
        Assert.Equal(relationshipsBefore, await host.Db.Relationships.AsNoTracking().Where(r => r.RepositoryId == repoId).CountAsync(Ct));
        Assert.Equal(filesBefore, await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repoId).CountAsync(Ct));

        var interpretations = await host.Interpretations.ListAsync(ws, repoId, null, true, Ct);
        Assert.NotEmpty(interpretations);
        var dupCount = await host.Db.AiInterpretations.IgnoreQueryFilters().CountAsync(i => i.RepositoryId == repoId, Ct);
        Assert.Equal(interpretations.Count, dupCount);
    }

    [Fact]
    public async Task Review_commands_are_workspace_scoped_and_default_read_hides_proposed()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (wsA, repoA) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        var (wsB, _) = await SeedForeignWorkspaceAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, wsA, repoA, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var proposed = await host.Interpretations.ListAsync(wsA, repoA, null, true, Ct);
        var interpretationId = proposed[0].Id;
        Assert.Equal(InterpretationStatus.Proposed, proposed[0].Status);

        var hidden = await host.Interpretations.ListAsync(wsA, repoA, null, false, Ct);
        Assert.Empty(hidden);

        var crossReject = await host.Review.RejectAsync(wsB, interpretationId, "reviewer", Ct);
        Assert.False(crossReject.Ok);
        var accept = await host.Review.AcceptAsync(wsA, interpretationId, "reviewer", Ct);
        Assert.True(accept.Ok);
        var accepted = await host.Interpretations.ListAsync(wsA, repoA, null, false, Ct);
        Assert.Single(accepted);
        Assert.Equal(InterpretationStatus.Accepted, accepted[0].Status);
    }

    private static async Task<List<Guid>> SnapshotSymbols(KnowledgeTestServices host, RepositoryId repoId) =>
        await host.Db.Symbols.AsNoTracking()
            .Where(s => s.RepositoryId == repoId)
            .OrderBy(s => s.Id)
            .Select(s => s.Id.Value)
            .ToListAsync(Ct);

    private static async Task<(WorkspaceId WorkspaceId, RepositoryId RepositoryId)> SeedForeignWorkspaceAsync(
        KnowledgeTestServices host,
        string location,
        CancellationToken ct)
    {
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-other-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws.Id,
            Name = "other",
            Location = location,
            DefaultBranch = GitFixtureRepo.DefaultBranch,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.AddRange(ws, repo);
        await host.Db.SaveChangesAsync(ct);
        return (ws.Id, repo.Id);
    }
}
