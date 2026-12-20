using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class WorkspaceListApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_list_is_newest_first_with_id_tiebreak_and_pages_with_cursor()
    {
        // Far-future timestamps keep these rows ahead of any workspace created by other tests in this fixture.
        var newest = new DateTimeOffset(2100, 1, 3, 0, 0, 0, TimeSpan.Zero);
        var tieA = await SeedAsync(newest.AddDays(-1));
        var tieB = await SeedAsync(newest.AddDays(-1));
        var top = await SeedAsync(newest);
        var oldest = await SeedAsync(newest.AddDays(-2));
        var tied = new[] { tieA, tieB }.OrderByDescending(id => id).ToList();
        var expected = new[] { top }.Concat(tied).Append(oldest).ToList();

        using var admin = factory.AdminClient();
        var first = await admin.GetAsync("/workspaces?limit=2", Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstBody = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(expected.Take(2), Ids(firstBody));
        var cursor = firstBody.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);

        var second = await admin.GetFromJsonAsync<JsonElement>(
            $"/workspaces?limit=2&cursor={Uri.EscapeDataString(cursor!)}", Ct);
        Assert.Equal(expected.Skip(2).Take(2), Ids(second));
    }

    [Fact]
    public async Task Limit_above_200_is_clamped_with_warning()
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 201; i++)
            {
                db.Workspaces.Add(new Workspace
                {
                    Id = WorkspaceId.New(),
                    Name = "bulk-" + Guid.NewGuid().ToString("N"),
                    CreatedAt = DateTimeOffset.UtcNow,
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        using var admin = factory.AdminClient();
        var body = await admin.GetFromJsonAsync<JsonElement>("/workspaces?limit=500", Ct);

        Assert.Equal(200, body.GetProperty("items").GetArrayLength());
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("nextCursor").ValueKind);
        Assert.Contains(
            body.GetProperty("warnings").EnumerateArray(),
            w => w.GetString()!.Contains("200", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Invalid_cursor_returns_400()
    {
        using var admin = factory.AdminClient();
        var response = await admin.GetAsync("/workspaces?cursor=not-a-cursor", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_limit_returns_400()
    {
        using var admin = factory.AdminClient();
        var response = await admin.GetAsync("/workspaces?limit=0", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Workspace_key_gets_404_like_other_admin_routes()
    {
        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        var response = await client.GetAsync("/workspaces", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task No_key_returns_401()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/workspaces", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_key_returns_401()
    {
        using var client = factory.WithBearer("not-the-admin-secret");
        var response = await client.GetAsync("/workspaces", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<Guid> SeedAsync(DateTimeOffset createdAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "ord-" + Guid.NewGuid().ToString("N"),
            CreatedAt = createdAt,
        };
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync(Ct);
        return ws.Id.Value;
    }

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => ApiFactory.ReadGuid(i, "id")).ToList();
}
