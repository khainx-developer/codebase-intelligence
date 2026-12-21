using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Ingestion;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestAdminKey = "bootstrap-admin-key-integration-tests";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();

    public string AllowedLocalRoot { get; } =
        Path.Combine(Path.GetTempPath(), "ci-api-" + Guid.NewGuid().ToString("N"));

    public string SecretsRoot { get; } =
        Path.Combine(Path.GetTempPath(), "ci-secrets-" + Guid.NewGuid().ToString("N"));

    public static string AdminKeyHash =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TestAdminKey))).ToLowerInvariant();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        Directory.CreateDirectory(AllowedLocalRoot);

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ConnectionString", _postgres.GetConnectionString());
        builder.UseSetting("Registration:AllowedLocalRoots:0", AllowedLocalRoot);
        builder.UseSetting("Git:MirrorRoot", Path.Combine(Path.GetTempPath(), "ci-git-" + Guid.NewGuid().ToString("N")));
        builder.UseSetting("Git:WorkRoot", Path.Combine(Path.GetTempPath(), "ci-work-" + Guid.NewGuid().ToString("N")));
        builder.UseSetting("Auth:AdminKeyHash", AdminKeyHash);
        builder.UseSetting("Secrets:RootPath", SecretsRoot);
        builder.UseSetting("TypeScriptAnalyzer:ToolDirectory", Path.Combine(FindRepositoryRoot(), "tools", "typescript-analyzer"));
        builder.ConfigureServices((ctx, services) =>
        {
            services.AddDotNetAnalysis();
            services.AddTypeScriptAnalysis(ctx.Configuration);
            services.AddIngestion(ctx.Configuration);
        });
    }

    public async Task DrainIngestionQueueAsync(CancellationToken ct)
    {
        await using var scope = Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<Application.Abstractions.Ingestion.IIngestionStore>();
        var pipeline = scope.ServiceProvider.GetRequiredService<IngestionPipeline>();
        for (var i = 0; i < 30; i++)
        {
            var job = await store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, ct);
            if (job is null)
            {
                return;
            }

            await pipeline.RunAsync(job, ct);
        }
    }

    public HttpClient AdminClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAdminKey);
        return client;
    }

    public HttpClient WithBearer(string key)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return client;
    }

    public async Task<(Guid WorkspaceId, string WorkspaceKey)> CreateWorkspaceWithKeyAsync(CancellationToken ct)
    {
        using var admin = AdminClient();
        var ws = await admin.PostAsJsonAsync("/workspaces", new { name = "w-" + Guid.NewGuid().ToString("N") }, ct);
        var wsBody = await ws.Content.ReadFromJsonAsync<JsonElement>(ct);
        var wsId = ReadGuid(wsBody, "id");
        var keyResp = await admin.PostAsJsonAsync($"/workspaces/{wsId}/api-keys", new { name = "default" }, ct);
        var keyBody = await keyResp.Content.ReadFromJsonAsync<JsonElement>(ct);
        var secret = keyBody.GetProperty("secret").GetString()!;
        return (wsId, secret);
    }

    public static Guid ReadGuid(JsonElement parent, string name)
    {
        var el = parent.GetProperty(name);
        return el.ValueKind == JsonValueKind.Object && el.TryGetProperty("value", out var nested)
            ? nested.GetGuid()
            : el.GetGuid();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public Task StopDatabaseAsync() => _postgres.StopAsync();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CodebaseIntelligence.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
