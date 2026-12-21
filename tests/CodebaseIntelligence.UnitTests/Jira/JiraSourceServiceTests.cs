using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Application.Jira;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class JiraSourceServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly WorkspaceId Workspace = WorkspaceId.New();

    private static JiraSourceInput Input(string projectKey = "PAY", string? token = "tok-123") =>
        new("https://example.atlassian.net", "a@b.c", projectKey, "customfield_10042", true, token);

    private static (JiraSourceService Service, FakeSources Sources, FakeSecrets Secrets) Build()
    {
        var sources = new FakeSources();
        var secrets = new FakeSecrets();
        return (new JiraSourceService(sources, secrets, TimeProvider.System), sources, secrets);
    }

    [Fact]
    public async Task Create_stores_the_token_as_a_secret_and_the_row_without_the_token()
    {
        var (service, sources, secrets) = Build();

        var result = await service.CreateAsync(Workspace, Input(), Ct);

        Assert.Equal(ServiceOutcome.Created, result.Outcome);
        var source = Assert.Single(sources.Rows);
        Assert.Equal("tok-123", secrets.Values[source.SecretName]);
        Assert.True(result.Value!.TokenSet);
    }

    [Fact]
    public async Task A_second_source_for_the_same_project_is_a_conflict_and_stores_nothing()
    {
        var (service, sources, secrets) = Build();
        await service.CreateAsync(Workspace, Input(), Ct);
        var before = secrets.Values.Count;

        var result = await service.CreateAsync(Workspace, Input(token: "other"), Ct);

        Assert.Equal(ServiceOutcome.Conflict, result.Outcome);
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
    public async Task A_project_key_cannot_change_on_update()
    {
        var (service, sources, _) = Build();
        var created = await service.CreateAsync(Workspace, Input("PAY"), Ct);

        var result = await service.UpdateAsync(Workspace, new JiraSourceId(created.Value!.Id.Value), Input("OPS"), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Equal("PAY", Assert.Single(sources.Rows).ProjectKey);
    }

    [Fact]
    public async Task Update_without_a_token_keeps_the_stored_secret()
    {
        var (service, _, secrets) = Build();
        var created = await service.CreateAsync(Workspace, Input(token: "original"), Ct);
        var name = JiraSourceSecrets.NameFor(new JiraSourceId(created.Value!.Id.Value));

        var result = await service.UpdateAsync(Workspace, new JiraSourceId(created.Value.Id.Value), Input(token: null), Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.Equal("original", secrets.Values[name]);
    }

    [Fact]
    public async Task Update_with_a_token_replaces_the_secret()
    {
        var (service, _, secrets) = Build();
        var created = await service.CreateAsync(Workspace, Input(token: "original"), Ct);
        var name = JiraSourceSecrets.NameFor(new JiraSourceId(created.Value!.Id.Value));

        await service.UpdateAsync(Workspace, new JiraSourceId(created.Value.Id.Value), Input(token: "rotated"), Ct);

        Assert.Equal("rotated", secrets.Values[name]);
    }

    [Fact]
    public async Task Delete_removes_the_row_and_the_secret()
    {
        var (service, sources, secrets) = Build();
        var created = await service.CreateAsync(Workspace, Input(), Ct);

        var result = await service.DeleteAsync(Workspace, new JiraSourceId(created.Value!.Id.Value), Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.Empty(sources.Rows);
        Assert.Empty(secrets.Values);
    }

    [Fact]
    public async Task Another_workspace_cannot_see_or_delete_a_source()
    {
        var (service, sources, _) = Build();
        var created = await service.CreateAsync(Workspace, Input(), Ct);

        var result = await service.DeleteAsync(WorkspaceId.New(), new JiraSourceId(created.Value!.Id.Value), Ct);

        Assert.Equal(ServiceOutcome.NotFound, result.Outcome);
        Assert.Single(sources.Rows);
    }

    [Fact]
    public void The_connection_never_prints_its_token()
    {
        var connection = new JiraConnection("https://example.atlassian.net", "a@b.c", "tok-SECRET");

        Assert.DoesNotContain("tok-SECRET", connection.ToString());
        Assert.Contains("redacted", connection.ToString());
    }

    private sealed class FakeSources : IJiraSourceStore
    {
        public List<JiraSource> Rows { get; } = [];
        public bool FailAdd { get; set; }

        public Task<IReadOnlyList<JiraSource>> ListAsync(WorkspaceId workspace, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JiraSource>>(Rows.Where(r => r.WorkspaceId == workspace).ToList());

        public Task<IReadOnlyList<JiraSource>> ListEnabledAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JiraSource>>(Rows.Where(r => r.Enabled).ToList());

        public Task<JiraSource?> GetAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.WorkspaceId == workspace && r.Id == id));

        public Task<bool> ProjectKeyExistsAsync(WorkspaceId workspace, string projectKey, CancellationToken ct) =>
            Task.FromResult(Rows.Any(r => r.WorkspaceId == workspace && r.ProjectKey == projectKey));

        public Task AddAsync(JiraSource source, CancellationToken ct)
        {
            if (FailAdd)
            {
                throw new InvalidOperationException("row save failed");
            }

            Rows.Add(source);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(JiraSource source, CancellationToken ct) => Task.CompletedTask;

        public Task<bool> DeleteAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct) =>
            Task.FromResult(Rows.RemoveAll(r => r.WorkspaceId == workspace && r.Id == id) > 0);
    }

    private sealed class FakeSecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];

        public Task SetAsync(string name, string value, CancellationToken ct)
        {
            Values[name] = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string name, CancellationToken ct) =>
            Task.FromResult(Values.GetValueOrDefault(name));

        public Task<bool> ExistsAsync(string name, CancellationToken ct) => Task.FromResult(Values.ContainsKey(name));

        public Task<bool> DeleteAsync(string name, CancellationToken ct) => Task.FromResult(Values.Remove(name));
    }
}
