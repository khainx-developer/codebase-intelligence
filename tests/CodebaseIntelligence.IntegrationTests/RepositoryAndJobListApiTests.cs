using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class RepositoryAndJobListApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Repository_list_returns_workspace_repositories_sorted_by_name()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var beta = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        using var alpha = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        await RegisterAsync(client, wsId, "beta", beta.Path);
        await RegisterAsync(client, wsId, "alpha", alpha.Path);

        var response = await client.GetAsync($"/workspaces/{wsId}/repositories", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["alpha", "beta"], items.Select(i => i.GetProperty("name").GetString()));
        Assert.Equal("main", items[0].GetProperty("defaultBranch").GetString());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("lastIndexedCommit").ValueKind);
        Assert.False(body.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task Repository_list_with_key_from_another_workspace_returns_404()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (_, keyB) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var clientA = factory.WithBearer(keyA);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        await RegisterAsync(clientA, wsA, "only", repo.Path);

        using var clientB = factory.WithBearer(keyB);
        var response = await clientB.GetAsync($"/workspaces/{wsA}/repositories", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Ingestion_job_list_is_newest_first_and_pages_with_cursor()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        using var other = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var repoId = await RegisterAsync(client, wsId, "repo", repo.Path);
        var otherId = await RegisterAsync(client, wsId, "other", other.Path);
        var start = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var oldest = await SeedJobAsync(wsId, repoId, start);
        var middle = await SeedJobAsync(wsId, repoId, start.AddMinutes(1));
        var newest = await SeedJobAsync(wsId, repoId, start.AddMinutes(2));
        await SeedJobAsync(wsId, otherId, start.AddMinutes(3));

        var first = await GetJobsAsync(client, wsId, repoId, "?limit=2");

        Assert.Equal([newest, middle], JobIds(first));
        var cursor = first.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);

        var second = await GetJobsAsync(client, wsId, repoId, $"?limit=2&cursor={Uri.EscapeDataString(cursor)}");

        Assert.Equal([oldest], JobIds(second));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Ingestion_job_list_pages_jobs_with_identical_creation_time_without_repeats()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var repoId = await RegisterAsync(client, wsId, "repo", repo.Path);
        var at = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        var a = await SeedJobAsync(wsId, repoId, at);
        var b = await SeedJobAsync(wsId, repoId, at);

        var first = await GetJobsAsync(client, wsId, repoId, "?limit=1");
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await GetJobsAsync(client, wsId, repoId, $"?limit=1&cursor={Uri.EscapeDataString(cursor!)}");

        var seen = JobIds(first).Concat(JobIds(second)).ToList();
        Assert.Equal(2, seen.Count);
        Assert.Equal(2, seen.Distinct().Count());
        Assert.Contains(a, seen);
        Assert.Contains(b, seen);
    }

    [Fact]
    public async Task Ingestion_job_list_with_key_from_another_workspace_returns_404()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (_, keyB) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var clientA = factory.WithBearer(keyA);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var repoId = await RegisterAsync(clientA, wsA, "only", repo.Path);
        await SeedJobAsync(wsA, repoId, DateTimeOffset.UtcNow);

        using var clientB = factory.WithBearer(keyB);
        var response = await clientB.GetAsync($"/workspaces/{wsA}/repositories/{repoId}/ingestions", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Ingestion_job_list_rejects_an_invalid_cursor()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        using var client = factory.WithBearer(key);
        using var repo = new Support.GitFixtureRepo(factory.AllowedLocalRoot);
        var repoId = await RegisterAsync(client, wsId, "repo", repo.Path);

        var response = await client.GetAsync(
            $"/workspaces/{wsId}/repositories/{repoId}/ingestions?cursor=not-a-cursor",
            Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<Guid> RegisterAsync(HttpClient client, Guid wsId, string name, string location)
    {
        var response = await client.PostAsJsonAsync(
            $"/workspaces/{wsId}/repositories",
            new { name, location, defaultBranch = "main" },
            Ct);
        response.EnsureSuccessStatusCode();
        return ApiFactory.ReadGuid(await response.Content.ReadFromJsonAsync<JsonElement>(Ct), "id");
    }

    private async Task<Guid> SeedJobAsync(Guid wsId, Guid repoId, DateTimeOffset createdAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = IngestionJobId.New();
        db.IngestionJobs.Add(new IngestionJob
        {
            Id = id,
            WorkspaceId = new WorkspaceId(wsId),
            RepositoryId = new RepositoryId(repoId),
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Succeeded,
            TargetCommitSha = Sha,
            Attempts = 1,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            CompletedAt = createdAt,
        });
        await db.SaveChangesAsync(Ct);
        return id.Value;
    }

    private static async Task<JsonElement> GetJobsAsync(HttpClient client, Guid wsId, Guid repoId, string query)
    {
        var response = await client.GetAsync($"/workspaces/{wsId}/repositories/{repoId}/ingestions{query}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static List<Guid> JobIds(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => ApiFactory.ReadGuid(i, "id")).ToList();
}
