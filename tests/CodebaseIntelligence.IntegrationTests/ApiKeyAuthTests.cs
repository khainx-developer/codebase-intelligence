using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class ApiKeyAuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Protected_routes_return_401_without_key()
    {
        using var client = factory.CreateClient();
        var routes = new[]
        {
            (HttpMethod.Post, "/workspaces"),
            (HttpMethod.Get, $"/workspaces/{Guid.NewGuid()}"),
            (HttpMethod.Get, $"/workspaces/{Guid.NewGuid()}/symbols?name=x"),
        };
        foreach (var (method, url) in routes)
        {
            var req = new HttpRequestMessage(method, url);
            if (method == HttpMethod.Post)
            {
                req.Content = JsonContent.Create(new { name = "x" });
            }

            var resp = await client.SendAsync(req, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            Assert.Equal(0, resp.Content.Headers.ContentLength ?? (await resp.Content.ReadAsByteArrayAsync(Ct)).Length);
        }
    }

    [Fact]
    public async Task Health_endpoints_stay_anonymous()
    {
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health", Ct)).StatusCode);
    }

    [Fact]
    public async Task Workspace_key_mismatch_returns_404()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (wsB, _) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(keyA);
        var resp = await client.GetAsync($"/workspaces/{wsB}/symbols?name=test", Ct);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        _ = wsA;
    }

    [Fact]
    public async Task Key_creation_returns_secret_once_and_revoke_blocks_access()
    {
        using var admin = factory.AdminClient();
        var ws = await admin.PostAsJsonAsync("/workspaces", new { name = "k-" + Guid.NewGuid().ToString("N") }, Ct);
        var wsId = ApiFactory.ReadGuid(await ws.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");
        var created = await admin.PostAsJsonAsync($"/workspaces/{wsId}/api-keys", new { name = "k1" }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var secret = body.GetProperty("secret").GetString()!;

        var listed = await admin.GetFromJsonAsync<JsonElement>($"/workspaces/{wsId}/api-keys", Ct);
        Assert.DoesNotContain("secret", listed.ToString(), StringComparison.OrdinalIgnoreCase);

        using var workspaceClient = factory.WithBearer(secret);
        var ok = await workspaceClient.GetAsync($"/workspaces/{wsId}/repositories/{Guid.NewGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, ok.StatusCode);

        var keyId = ApiFactory.ReadGuid(body, "id");
        await admin.DeleteAsync($"/workspaces/{wsId}/api-keys/{keyId}", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await workspaceClient.GetAsync($"/workspaces/{wsId}/symbols?name=x", Ct)).StatusCode);
    }

    [Fact]
    public async Task Stored_hash_is_32_bytes_not_equal_to_secret()
    {
        using var admin = factory.AdminClient();
        var wsId = ApiFactory.ReadGuid(
            await (await admin.PostAsJsonAsync("/workspaces", new { name = "h-" + Guid.NewGuid().ToString("N") }, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct),
            "id");
        var created = await admin.PostAsJsonAsync($"/workspaces/{wsId}/api-keys", new { name = "k1" }, Ct);
        var secret = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.ApiKeys.AsNoTracking().SingleAsync(k => k.WorkspaceId == new WorkspaceId(wsId), Ct);
        Assert.Equal(32, row.KeyHash.Length);
        Assert.NotEqual(row.KeyHash, Encoding.UTF8.GetBytes(secret));
        Assert.Equal(row.KeyHash, ApiKeyGenerator.Hash(secret));
    }
}
