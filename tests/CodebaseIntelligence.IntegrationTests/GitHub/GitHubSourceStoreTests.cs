using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.GitHub;
using CodebaseIntelligence.IntegrationTests.Git;
using Microsoft.EntityFrameworkCore;
using static CodebaseIntelligence.IntegrationTests.Git.GitStoreTestData;

namespace CodebaseIntelligence.IntegrationTests.GitHub;

public sealed class GitHubSourceStoreTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GitHubSource NewSource(WorkspaceId ws, RepositoryId repo, bool enabled = true) => new()
    {
        Id = GitHubSourceId.New(),
        WorkspaceId = ws,
        RepositoryId = repo,
        Owner = "acme",
        Name = "shop",
        Enabled = enabled,
        CreatedAt = T1,
        UpdatedAt = T1,
    };

    [Fact]
    public async Task Sources_can_be_added_read_updated_and_deleted()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var source = NewSource(ws, repo);
        await using (var db = postgres.CreateContext())
        {
            var store = new GitHubSourceStore(db);
            Assert.True(await store.RepositoryExistsAsync(ws, repo, Ct));
            Assert.False(await store.RepositoryHasSourceAsync(ws, repo, Ct));
            await store.AddAsync(source, Ct);
            Assert.True(await store.RepositoryHasSourceAsync(ws, repo, Ct));
        }

        await using (var db = postgres.CreateContext())
        {
            var store = new GitHubSourceStore(db);
            var loaded = await store.GetAsync(ws, source.Id, Ct);
            Assert.NotNull(loaded);
            Assert.Equal("acme", loaded.Owner);
            Assert.Equal(repo, loaded.RepositoryId);
            Assert.Equal("github-source/" + source.Id, loaded.SecretName);

            loaded.Owner = "globex";
            loaded.Enabled = false;
            loaded.UpdatedAt = T1.AddDays(1);
            await store.UpdateAsync(loaded, Ct);
        }

        await using (var db = postgres.CreateContext())
        {
            var store = new GitHubSourceStore(db);
            var updated = await store.GetAsync(ws, source.Id, Ct);
            Assert.NotNull(updated);
            Assert.Equal("globex", updated.Owner);
            Assert.False(updated.Enabled);
            Assert.Equal(T1.AddDays(1), updated.UpdatedAt);
            Assert.Equal([source.Id], (await store.ListAsync(ws, Ct)).Select(s => s.Id));
            Assert.DoesNotContain(await store.ListEnabledAsync(Ct), s => s.Id == source.Id);

            Assert.True(await store.DeleteAsync(ws, source.Id, Ct));
            Assert.False(await store.DeleteAsync(ws, source.Id, Ct));
            Assert.Null(await store.GetAsync(ws, source.Id, Ct));
        }
    }

    [Fact]
    public async Task Enabled_listing_spans_workspaces_but_other_operations_do_not()
    {
        var (wsA, repoA) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var (wsB, repoB) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        var a = NewSource(wsA, repoA);
        var b = NewSource(wsB, repoB);
        await using var db = postgres.CreateContext();
        var store = new GitHubSourceStore(db);
        await store.AddAsync(a, Ct);
        await store.AddAsync(b, Ct);

        var enabled = (await store.ListEnabledAsync(Ct)).Select(s => s.Id).ToList();
        Assert.Contains(a.Id, enabled);
        Assert.Contains(b.Id, enabled);
        Assert.Equal([a.Id], (await store.ListAsync(wsA, Ct)).Select(s => s.Id));
        Assert.Null(await store.GetAsync(wsA, b.Id, Ct));
        Assert.False(await store.DeleteAsync(wsA, b.Id, Ct));
        Assert.False(await store.RepositoryExistsAsync(wsA, repoB, Ct));
        Assert.False(await store.RepositoryHasSourceAsync(wsA, repoB, Ct));
    }

    [Fact]
    public async Task A_repository_can_have_only_one_source()
    {
        var (ws, repo) = await NewWorkspaceAndRepoAsync(postgres, Ct);
        await using var db = postgres.CreateContext();
        var store = new GitHubSourceStore(db);
        await store.AddAsync(NewSource(ws, repo), Ct);

        await Assert.ThrowsAsync<DbUpdateException>(() => store.AddAsync(NewSource(ws, repo), Ct));
    }
}
