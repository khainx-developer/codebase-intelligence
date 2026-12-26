using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.UnitTests.GitHub;

public sealed class GitHubSourceServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly WorkspaceId Workspace = WorkspaceId.New();
    private static readonly RepositoryId Repo = RepositoryId.New();

    private static GitHubSourceInput Input(string owner = "acme", string name = "shop", string? token = "tok-123", RepositoryId? repo = null) =>
        new(repo ?? Repo, owner, name, true, token);

    private static (GitHubSourceService Service, FakeSources Sources, FakeSecretStore Secrets) Build()
    {
        var sources = new FakeSources();
        var secrets = new FakeSecretStore();
        return (new GitHubSourceService(sources, secrets, TimeProvider.System), sources, secrets);
    }

    [Theory]
    [InlineData("", "shop")]
    [InlineData("acme", "")]
    [InlineData("ac/me", "shop")]
    [InlineData("acme", "sh op")]
    [InlineData("acme", "..")]
    public async Task An_invalid_owner_or_name_is_rejected_and_stores_nothing(string owner, string name)
    {
        var (service, sources, secrets) = Build();

        var result = await service.CreateAsync(Workspace, Input(owner, name), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Empty(sources.Rows);
        Assert.Empty(secrets.Values);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_token_on_create_is_rejected(string? token)
    {
        var (service, sources, secrets) = Build();

        var result = await service.CreateAsync(Workspace, Input(token: token), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Empty(sources.Rows);
        Assert.Empty(secrets.Values);
    }

    [Fact]
    public async Task A_token_with_whitespace_is_rejected()
    {
        var (service, sources, _) = Build();

        var result = await service.CreateAsync(Workspace, Input(token: "tok 123"), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Empty(sources.Rows);
    }

    [Fact]
    public async Task Create_stores_the_token_as_a_secret_and_the_dto_says_only_that_a_token_is_set()
    {
        var (service, sources, secrets) = Build();

        var result = await service.CreateAsync(Workspace, Input(), Ct);

        Assert.Equal(ServiceOutcome.Created, result.Outcome);
        var source = Assert.Single(sources.Rows);
        Assert.Equal("tok-123", secrets.Values[source.SecretName]);
        Assert.True(result.Value!.TokenSet);
        Assert.DoesNotContain("tok-123", System.Text.Json.JsonSerializer.Serialize(result.Value));
    }

    [Fact]
    public async Task An_unknown_repository_is_not_found_and_a_second_source_for_a_repository_conflicts()
    {
        var (service, sources, secrets) = Build();
        sources.KnownRepositories.Add(Repo);

        var missing = await service.CreateAsync(Workspace, Input(repo: RepositoryId.New()), Ct);
        await service.CreateAsync(Workspace, Input(), Ct);
        var before = secrets.Values.Count;
        var duplicate = await service.CreateAsync(Workspace, Input(token: "other"), Ct);

        Assert.Equal(ServiceOutcome.NotFound, missing.Outcome);
        Assert.Equal(ServiceOutcome.Conflict, duplicate.Outcome);
        Assert.Single(sources.Rows);
        Assert.Equal(before, secrets.Values.Count);
    }

    [Fact]
    public async Task When_the_row_cannot_be_saved_the_secret_is_removed_again()
    {
        var (service, sources, secrets) = Build();
        sources.FailAdd = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(Workspace, Input(), Ct));

        Assert.Empty(secrets.Values);
    }

    [Fact]
    public async Task Update_without_a_token_keeps_the_stored_secret_and_with_a_token_replaces_it()
    {
        var (service, sources, secrets) = Build();
        var created = await service.CreateAsync(Workspace, Input(token: "original"), Ct);
        var id = created.Value!.Id;
        var name = GitHubSourceSecrets.NameFor(id);

        var kept = await service.UpdateAsync(Workspace, id, Input(name: "shop2", token: null), Ct);
        Assert.Equal(ServiceOutcome.Ok, kept.Outcome);
        Assert.Equal("original", secrets.Values[name]);
        Assert.Equal("shop2", Assert.Single(sources.Rows).Name);

        await service.UpdateAsync(Workspace, id, Input(token: "rotated"), Ct);
        Assert.Equal("rotated", secrets.Values[name]);
    }

    [Fact]
    public async Task The_repository_of_a_source_cannot_change()
    {
        var (service, sources, _) = Build();
        var created = await service.CreateAsync(Workspace, Input(), Ct);

        var result = await service.UpdateAsync(Workspace, created.Value!.Id, Input(repo: RepositoryId.New()), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Equal(Repo, Assert.Single(sources.Rows).RepositoryId);
    }

    [Fact]
    public async Task Delete_removes_the_row_and_the_secret_and_another_workspace_cannot_delete()
    {
        var (service, sources, secrets) = Build();
        var created = await service.CreateAsync(Workspace, Input(), Ct);

        var foreign = await service.DeleteAsync(WorkspaceId.New(), created.Value!.Id, Ct);
        Assert.Equal(ServiceOutcome.NotFound, foreign.Outcome);
        Assert.Single(sources.Rows);
        Assert.Single(secrets.Values);

        var result = await service.DeleteAsync(Workspace, created.Value.Id, Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.Empty(sources.Rows);
        Assert.Empty(secrets.Values);
    }

    internal sealed class FakeSources : IGitHubSourceStore
    {
        public List<GitHubSource> Rows { get; } = [];
        public HashSet<RepositoryId> KnownRepositories { get; } = [Repo];
        public bool FailAdd { get; set; }

        public Task<IReadOnlyList<GitHubSource>> ListAsync(WorkspaceId workspace, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GitHubSource>>(Rows.Where(r => r.WorkspaceId == workspace).ToList());

        public Task<IReadOnlyList<GitHubSource>> ListEnabledAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GitHubSource>>(Rows.Where(r => r.Enabled).ToList());

        public Task<GitHubSource?> GetAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.WorkspaceId == workspace && r.Id == id));

        public Task<bool> RepositoryHasSourceAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
            Task.FromResult(Rows.Any(r => r.WorkspaceId == workspace && r.RepositoryId == repository));

        public Task<bool> RepositoryExistsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
            Task.FromResult(KnownRepositories.Contains(repository));

        public Task AddAsync(GitHubSource source, CancellationToken ct)
        {
            if (FailAdd)
            {
                throw new InvalidOperationException("row save failed");
            }

            Rows.Add(source);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(GitHubSource source, CancellationToken ct) => Task.CompletedTask;

        public Task<bool> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct) =>
            Task.FromResult(Rows.RemoveAll(r => r.WorkspaceId == workspace && r.Id == id) > 0);
    }
}
