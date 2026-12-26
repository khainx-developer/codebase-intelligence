using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CodebaseIntelligence.IntegrationTests;

/// <summary>
/// GitHub sources over the admin API (ADR 0037). The secret store is replaced by an in-memory fake, because the real
/// one uses Windows DPAPI and these tests must run on every host.
/// </summary>
public sealed class GitHubSourceApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly InMemorySecrets _secrets = new();

    private WebApplicationFactory<Program> FakedFactory() =>
        factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<ISecretStore>();
            services.AddSingleton<ISecretStore>(_secrets);
        }));

    private static HttpClient Admin(WebApplicationFactory<Program> f)
    {
        var client = f.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiFactory.TestAdminKey);
        return client;
    }

    private async Task<(Guid Workspace, string Key, Guid Repository)> WorkspaceWithRepositoryAsync()
    {
        var (workspace, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var created = await client.PostAsJsonAsync($"/workspaces/{workspace}/repositories", new { name = "r", location = repo.Path, defaultBranch = "main" }, Ct);
        created.EnsureSuccessStatusCode();
        var id = ApiFactory.ReadGuid(await created.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");
        return (workspace, key, id);
    }

    private static object Body(Guid repository, string? token, string owner = "acme", string name = "shop", bool enabled = true) =>
        new { repositoryId = repository, owner, name, enabled, apiToken = token };

    private static string NewToken() => "test-pat-not-real-" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Creating_a_source_stores_the_token_in_the_secret_store_and_never_returns_it()
    {
        using var app = FakedFactory();
        using var admin = Admin(app);
        var (workspace, _, repository) = await WorkspaceWithRepositoryAsync();
        var token = NewToken();

        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, token), Ct);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var text = await created.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(token, text);
        Assert.Contains("\"tokenSet\":true", text);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(text).RootElement, "id");
        Assert.Equal(token, _secrets.Values[GitHubSourceSecrets.NameFor(new GitHubSourceId(id))]);

        var listed = await admin.GetStringAsync($"/workspaces/{workspace}/github-sources", Ct);
        Assert.DoesNotContain(token, listed);
        Assert.Contains(id.ToString(), listed);
        Assert.Contains("\"owner\":\"acme\"", listed);
    }

    [Fact]
    public async Task Invalid_unknown_and_duplicate_sources_are_rejected_without_storing_a_token()
    {
        using var app = FakedFactory();
        using var admin = Admin(app);
        var (workspace, _, repository) = await WorkspaceWithRepositoryAsync();

        var noToken = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, null), Ct);
        var badOwner = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, NewToken(), owner: "a/b"), Ct);
        var unknown = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(Guid.NewGuid(), NewToken()), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badOwner.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(_secrets.Values);

        var first = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, NewToken()), Ct);
        var second = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, NewToken()), Ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Single(_secrets.Values);
    }

    [Fact]
    public async Task Updating_without_a_token_keeps_the_stored_token()
    {
        using var app = FakedFactory();
        using var admin = Admin(app);
        var (workspace, _, repository) = await WorkspaceWithRepositoryAsync();
        var token = NewToken();
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, token), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");

        var updated = await admin.PutAsJsonAsync($"/workspaces/{workspace}/github-sources/{id}", Body(repository, null, owner: "globex", name: "cart", enabled: false), Ct);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var text = await updated.Content.ReadAsStringAsync(Ct);
        Assert.Contains("\"owner\":\"globex\"", text);
        Assert.Contains("\"name\":\"cart\"", text);
        Assert.Contains("\"enabled\":false", text);
        Assert.Contains("\"tokenSet\":true", text);
        Assert.DoesNotContain(token, text);
        Assert.Equal(token, _secrets.Values[GitHubSourceSecrets.NameFor(new GitHubSourceId(id))]);

        var rotated = NewToken();
        await admin.PutAsJsonAsync($"/workspaces/{workspace}/github-sources/{id}", Body(repository, rotated), Ct);
        Assert.Equal(rotated, _secrets.Values[GitHubSourceSecrets.NameFor(new GitHubSourceId(id))]);
    }

    [Fact]
    public async Task Deleting_a_source_removes_its_row_and_its_token()
    {
        using var app = FakedFactory();
        using var admin = Admin(app);
        var (workspace, _, repository) = await WorkspaceWithRepositoryAsync();
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/github-sources", Body(repository, NewToken()), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");

        var deleted = await admin.DeleteAsync($"/workspaces/{workspace}/github-sources/{id}", Ct);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Empty(_secrets.Values);
        Assert.DoesNotContain(id.ToString(), await admin.GetStringAsync($"/workspaces/{workspace}/github-sources", Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/workspaces/{workspace}/github-sources/{id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Another_workspace_cannot_list_update_delete_or_attach_to_a_source()
    {
        using var app = FakedFactory();
        using var admin = Admin(app);
        var (workspaceA, _, repositoryA) = await WorkspaceWithRepositoryAsync();
        var (workspaceB, _, _) = await WorkspaceWithRepositoryAsync();
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspaceA}/github-sources", Body(repositoryA, NewToken()), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");

        Assert.DoesNotContain(id.ToString(), await admin.GetStringAsync($"/workspaces/{workspaceB}/github-sources", Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/workspaces/{workspaceB}/github-sources/{id}", Body(repositoryA, null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/workspaces/{workspaceB}/github-sources/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/workspaces/{workspaceB}/github-sources", Body(repositoryA, NewToken()), Ct)).StatusCode);
        Assert.Contains(id.ToString(), await admin.GetStringAsync($"/workspaces/{workspaceA}/github-sources", Ct));
    }

    [Fact]
    public async Task Source_routes_need_the_admin_key()
    {
        using var app = FakedFactory();
        var (workspace, key, _) = await WorkspaceWithRepositoryAsync();
        using var anonymous = app.CreateClient();
        using var workspaceKey = app.CreateClient();
        workspaceKey.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/workspaces/{workspace}/github-sources", Ct)).StatusCode);
        var denied = await workspaceKey.GetAsync($"/workspaces/{workspace}/github-sources", Ct);
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
    }

    private sealed class InMemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];

        public Task SetAsync(string name, string value, CancellationToken ct)
        {
            Values[name] = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string name, CancellationToken ct) => Task.FromResult(Values.GetValueOrDefault(name));

        public Task<bool> ExistsAsync(string name, CancellationToken ct) => Task.FromResult(Values.ContainsKey(name));

        public Task<bool> DeleteAsync(string name, CancellationToken ct) => Task.FromResult(Values.Remove(name));
    }
}
