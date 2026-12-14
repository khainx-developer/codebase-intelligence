using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.IntegrationTests.Fixtures;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class QueryApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exit_scenario_indexes_csharp_and_typescript_and_queries()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var csRepo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        QueryFixtures.WriteMinimalCSharp(csRepo);
        var csSha = csRepo.Commit("cs");
        using var tsRepo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        QueryFixtures.WriteMinimalTypeScript(tsRepo);
        var tsSha = tsRepo.Commit("ts");

        var csReg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "dotnet", location = csRepo.Path, defaultBranch = "main" },
            Ct);
        var csRepoId = ApiFactory.ReadGuid(await csReg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");
        var tsReg = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name = "ts", location = tsRepo.Path, defaultBranch = "main" },
            Ct);
        var tsRepoId = ApiFactory.ReadGuid(await tsReg.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");

        await EnqueueAndDrain(client, wsId, csRepoId, csSha);
        await EnqueueAndDrain(client, wsId, tsRepoId, tsSha);

        var files = await client.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/files?q=customer&limit=10", Ct);
        Assert.True(files.GetProperty("items").GetArrayLength() >= 1);

        var dependencyEdges = 0;
        foreach (var name in new[] { "Customer", "CustomerRepository" })
        {
            var exact = await client.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/symbols?name={name}", Ct);
            Assert.True(exact.GetProperty("items").GetArrayLength() >= 1);
            var fts = await client.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/symbols/search?q=customer%20repository", Ct);
            Assert.True(fts.GetProperty("items").GetArrayLength() >= 1);
            var symbolId = exact.GetProperty("items")[0].GetProperty("id");
            var detail = await client.GetAsync($"/workspaces/{wsId}/symbols/{ReadId(symbolId)}", Ct);
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            var deps = await client.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/symbols/{ReadId(symbolId)}/dependencies?depth=2", Ct);
            dependencyEdges += deps.GetProperty("items").GetArrayLength();
        }

        Assert.True(dependencyEdges >= 1);
    }

    [Fact]
    public async Task Whitespace_fts_query_returns_400()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        var resp = await client.GetAsync($"/workspaces/{wsId}/symbols/search?q=%20%20", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Invalid_limit_and_depth_return_400()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/workspaces/{wsId}/symbols?name=x&limit=0", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/workspaces/{wsId}/symbols/{Guid.NewGuid()}/dependencies?depth=4", Ct)).StatusCode);
    }

    private async Task EnqueueAndDrain(HttpClient client, Guid wsId, Guid repoId, string sha)
    {
        await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions",
            new { commitSha = sha },
            Ct);
        await factory.DrainIngestionQueueAsync(Ct);
    }

    private static Guid ReadId(JsonElement id) =>
        id.ValueKind == JsonValueKind.Object ? id.GetProperty("value").GetGuid() : id.GetGuid();
}
