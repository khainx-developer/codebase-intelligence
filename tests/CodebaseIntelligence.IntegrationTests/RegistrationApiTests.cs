using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class RegistrationApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Workspace_create_and_conflict()
    {
        using var client = factory.AdminClient();
        var name = "ws-" + Guid.NewGuid().ToString("N");
        var first = await client.PostAsJsonAsync("/workspaces", new { name }, Ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var second = await client.PostAsJsonAsync("/workspaces", new { name }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Repository_registers_under_workspace_with_local_allow_list()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var payload = new { name = "payments", location = repo.Path, defaultBranch = "main" };
        var response = await client.PostAsJsonAsync($"/workspaces/{wsId}/repositories", payload, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(wsId, ApiFactory.ReadGuid(body, "workspaceId"));
    }

    [Fact]
    public async Task Repository_duplicate_name_in_same_workspace_returns_409()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var payload = new { name = "dup", location = repo.Path, defaultBranch = "main" };
        await client.PostAsJsonAsync($"/workspaces/{wsId}/repositories", payload, Ct);
        var second = await client.PostAsJsonAsync($"/workspaces/{wsId}/repositories", payload, Ct);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Cross_workspace_repository_get_returns_404()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (wsB, keyB) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var clientA = factory.WithBearer(keyA);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var created = await clientA.PostAsJsonAsync(
            $"/workspaces/{wsA}/repositories",
            new { name = "r", location = repo.Path, defaultBranch = "main" },
            Ct);
        var repoId = ApiFactory.ReadGuid(await created.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        using var clientB = factory.WithBearer(keyB);
        var wrong = await clientB.GetAsync($"/workspaces/{wsB}/repositories/{repoId}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
    }

    [Fact]
    public async Task Enqueue_ingestion_returns_queued_job()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        repo.Write("a.cs", "class A {}");
        var sha = repo.Commit("c1");
        var reg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "r", location = repo.Path, defaultBranch = "main" },
            Ct);
        var repoId = ApiFactory.ReadGuid(await reg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        var enqueue = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { commitSha = sha },
            Ct);
        Assert.Equal(HttpStatusCode.Created, enqueue.StatusCode);
        var job = await enqueue.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Queued", job.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Enqueue_ingestion_without_commit_sha_is_accepted()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        repo.Write("a.cs", "class A {}");
        repo.Commit("c1");
        var reg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "r", location = repo.Path, defaultBranch = "main" },
            Ct);
        var repoId = ApiFactory.ReadGuid(await reg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        var enqueue = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { },
            Ct);
        Assert.Equal(HttpStatusCode.Created, enqueue.StatusCode);
    }

    [Fact]
    public async Task Invalid_location_returns_400()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        var response = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "bad", location = "ext::sh", defaultBranch = "main" },
            Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Second_enqueue_while_active_returns_same_job()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        repo.Write("a.cs", "class A {}");
        var sha = repo.Commit("c1");
        var reg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "r", location = repo.Path, defaultBranch = "main" },
            Ct);
        var repoId = ApiFactory.ReadGuid(await reg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        var first = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { commitSha = sha },
            Ct);
        var firstId = ApiFactory.ReadGuid(await first.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        var second = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { commitSha = sha },
            Ct);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondId = ApiFactory.ReadGuid(await second.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");
        Assert.Equal(firstId, secondId);
    }

    [Fact]
    public async Task Enqueue_malformed_sha_returns_400()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var reg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "r", location = repo.Path, defaultBranch = "main" },
            Ct);
        var repoId = ApiFactory.ReadGuid(await reg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        var response = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { commitSha = "not-a-sha" },
            Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
