using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class McpAuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("Basic abc")]
    [InlineData("Bearer ")]
    [InlineData("Bearer not-a-valid-key")]
    public async Task Mcp_returns_401_for_invalid_auth(string? authorization)
    {
        using var client = factory.CreateClient();
        if (authorization is not null)
        {
            client.DefaultRequestHeaders.Authorization = AuthenticationHeaderValue.Parse(authorization);
        }

        var resp = await PostInitializeAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Revoked_and_expired_keys_return_401()
    {
        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var prefix = key.Split('_')[1];
        var row = await db.ApiKeys.IgnoreQueryFilters().SingleAsync(k => k.Prefix == prefix, Ct);
        row.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostInitializeAsync(factory.WithBearer(key))).StatusCode);

        var (_, key2) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var prefix2 = key2.Split('_')[1];
        var row2 = await db.ApiKeys.IgnoreQueryFilters().SingleAsync(k => k.Prefix == prefix2, Ct);
        row2.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1);
        await db.SaveChangesAsync(Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostInitializeAsync(factory.WithBearer(key2))).StatusCode);
    }

    [Fact]
    public async Task Admin_key_returns_404_without_audit_rows()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var before = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ToolCallAudits.IgnoreQueryFilters().CountAsync(Ct);

        using var client = factory.AdminClient();
        Assert.Equal(HttpStatusCode.NotFound, (await PostInitializeAsync(client)).StatusCode);

        var after = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ToolCallAudits.IgnoreQueryFilters().CountAsync(Ct);
        Assert.Equal(before, after);
    }

    private static Task<HttpResponseMessage> PostInitializeAsync(HttpClient client)
    {
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2024-11-05",
                capabilities = new { },
                clientInfo = new { name = "tests", version = "1" },
            },
        });
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        return client.PostAsync("/mcp", content, Ct);
    }
}
