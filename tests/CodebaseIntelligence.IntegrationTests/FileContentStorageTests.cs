using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(SemanticKnowledgeTestSequence.Name)]
public sealed class FileContentStorageTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Repeat_ingest_backfills_missing_artifact_hashes_without_duplicating_files()
    {
        using var fixture = new GitFixtureRepo();
        SemanticFixtures.WritePaymentsRepository(fixture);
        var sha = fixture.Commit("init");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);

        Assert.False(await MissingArtifactHashAsync(host, repoId));
        var currentBefore = await CurrentFileCountAsync(host, repoId);
        Assert.True(currentBefore > 0);

        // Rows written before content was stored have no artifact hash.
        await host.Db.Files.IgnoreQueryFilters()
            .Where(f => f.RepositoryId == repoId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.ArtifactSha256, (string?)null), Ct);
        Assert.True(await MissingArtifactHashAsync(host, repoId));

        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);

        Assert.False(await MissingArtifactHashAsync(host, repoId));
        Assert.Equal(currentBefore, await CurrentFileCountAsync(host, repoId));
    }

    private static Task<bool> MissingArtifactHashAsync(KnowledgeTestServices host, RepositoryId repoId) =>
        host.Db.Files.IgnoreQueryFilters().AnyAsync(
            f => f.RepositoryId == repoId && f.ValidToVersion == null && f.ArtifactSha256 == null,
            Ct);

    private static Task<int> CurrentFileCountAsync(KnowledgeTestServices host, RepositoryId repoId) =>
        host.Db.Files.IgnoreQueryFilters().CountAsync(
            f => f.RepositoryId == repoId && f.ValidToVersion == null,
            Ct);
}
