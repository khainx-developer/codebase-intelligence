using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Requirements;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class DegradedSearchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Warning = "Retrieval degraded: vector search unavailable; using exact and full-text only.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> WithModelServerDown() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmbeddingProvider>();
            services.AddSingleton<IEmbeddingProvider, DownEmbeddingProvider>();
        }));

    private async Task<(Guid Workspace, string Key)> SeedAsync()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsId), "code", Ct);
        await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsId), repo.Id, "Needle", "App.Needle", Ct);
        return (wsId, key);
    }

    [Fact]
    public async Task Api_returns_200_with_exact_results_and_the_warning_while_the_model_server_is_down()
    {
        var (wsId, key) = await SeedAsync();
        await using var down = WithModelServerDown();
        using var client = down.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);

        var response = await client.GetAsync($"/workspaces/{wsId}/knowledge/context?question=App.Needle", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Contains(json.GetProperty("facts").EnumerateArray(), f => f.GetProperty("title").GetString() == "App.Needle");
        Assert.Contains(json.GetProperty("warnings").EnumerateArray(), w => w.GetString() == Warning);
    }

    [Fact]
    public async Task Mcp_tool_returns_the_same_results_and_warning_while_the_model_server_is_down()
    {
        var (wsId, key) = await SeedAsync();
        await using var down = WithModelServerDown();
        using var http = down.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", key);
        var api = await http.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/knowledge/context?question=App.Needle", Ct);

        await using var client = await McpTestSupport.ConnectAsync(down, key, Ct);
        var result = await client.CallToolAsync(
            "get_knowledge_context",
            new Dictionary<string, object?> { ["question"] = "App.Needle" },
            cancellationToken: Ct);

        Assert.NotEqual(true, result.IsError);
        var mcp = McpTestSupport.ParseToolJson(result);
        Assert.Contains(mcp.GetProperty("warnings").EnumerateArray(), w => w.GetString() == Warning);
        Assert.Equal(
            api.GetProperty("facts").EnumerateArray().Select(f => f.GetProperty("title").GetString()).ToList(),
            mcp.GetProperty("facts").EnumerateArray().Select(f => f.GetProperty("title").GetString()).ToList());
        Assert.Contains(mcp.GetProperty("facts").EnumerateArray(), f => f.GetProperty("title").GetString() == "App.Needle");
    }

    private sealed class DownEmbeddingProvider : IEmbeddingProvider
    {
        public string Model => "down";
        public int Dimension => 384;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) =>
            throw new EmbeddingUnavailableException("model server is down");
    }
}
