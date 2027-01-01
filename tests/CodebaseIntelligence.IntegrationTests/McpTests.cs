using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Requirements;
using CodebaseIntelligence.IntegrationTests.Support;
using CodebaseIntelligence.Mcp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class McpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Server_instructions_tell_agents_to_use_knowledge_tools_before_grep()
    {
        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        var instructions = client.ServerInstructions;
        Assert.Contains("Use before Grep or Read", instructions);
        Assert.Contains("get_knowledge_context", instructions);
        Assert.Contains("get_issue_context", instructions);
    }

    [Fact]
    public async Task Tools_list_exposes_all_tools_with_schemas()
    {
        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        var tools = await client.ListToolsAsync(cancellationToken: Ct);
        var names = tools.Select(t => t.Name).OrderBy(n => n).ToArray();
        Assert.Equal(
            ["get_architecture", "get_dependencies", "get_document_section", "get_issue_context", "get_knowledge_context", "get_related_issues", "get_symbol", "list_repositories", "search_code", "search_documentation", "search_requirements"],
            names);
        foreach (var tool in tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.NotEqual(JsonValueKind.Undefined, tool.JsonSchema.ValueKind);
        }

        var search = tools.Single(t => t.Name == "search_code");
        var schema = JsonSerializer.SerializeToElement(search.JsonSchema!);
        var props = schema.GetProperty("properties");
        Assert.Contains("query", schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("string", McpTestSupport.SchemaPropertyType(props.GetProperty("query")));
        Assert.Equal("integer", McpTestSupport.SchemaPropertyType(props.GetProperty("limit")));
        foreach (var name in new[] { "cursor", "repositoryId", "kind", "language" })
        {
            Assert.Equal("string", McpTestSupport.SchemaPropertyType(props.GetProperty(name)));
        }

        Assert.DoesNotContain(tools, t => JsonSerializer.Serialize(t.JsonSchema).Contains("workspace", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task List_repositories_is_workspace_scoped()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (wsB, _) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsA), "a1", Ct);
        await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsA), "a2", Ct);
        await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsB), "b1", Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, keyA, Ct);
        var result = await client.CallToolAsync("list_repositories", new Dictionary<string, object?>(), cancellationToken: Ct);
        var json = McpTestSupport.ParseToolJson(result);
        Assert.Equal(2, json.GetProperty("items").GetArrayLength());
        Assert.False(json.TryGetProperty("location", out _));
        var names = json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).OrderBy(n => n).ToArray();
        Assert.Equal(["a1", "a2"], names);
    }

    [Fact]
    public async Task Search_and_get_symbol_match_application_service()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var query = scope.ServiceProvider.GetRequiredService<IKnowledgeQueryService>();
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsId), "code", Ct);
        var seeded = await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsId), repo.Id, "Needle", "App.Needle", Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        var toolResult = await client.CallToolAsync(
            "search_code",
            new Dictionary<string, object?> { ["query"] = "Needle" },
            cancellationToken: Ct);
        var mcpJson = McpTestSupport.ParseToolJson(toolResult);

        var appResult = await query.SearchSymbolsAsync(
            new WorkspaceId(wsId),
            "Needle",
            new SymbolFilter(null, null, null),
            new PageRequest(null, null),
            Ct);
        var appJson = JsonSerializer.SerializeToElement(appResult.Value, McpTestSupport.JsonOptions);
        Assert.Equal(appJson.ToString(), mcpJson.ToString());

        var detail = await client.CallToolAsync(
            "get_symbol",
            new Dictionary<string, object?> { ["symbolId"] = seeded.SymbolId.Value.ToString() },
            cancellationToken: Ct);
        var detailJson = McpTestSupport.ParseToolJson(detail);
        Assert.Equal("Deterministic", detailJson.GetProperty("origin").GetString());
        Assert.False(string.IsNullOrEmpty(detailJson.GetProperty("analyzerVersion").GetString()));
        Assert.Equal(seeded.Path, detailJson.GetProperty("evidence").GetProperty("path").GetString());
    }

    [Fact]
    public async Task Limit_zero_errors_and_high_limit_clamps()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsId), "bulk", Ct);
        await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsId), repo.Id, "S1", "Ns.S1", Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        var bad = await client.CallToolAsync(
            "search_code",
            new Dictionary<string, object?> { ["query"] = "S1", ["limit"] = 0 },
            cancellationToken: Ct);
        Assert.True(bad.IsError);

        var clamped = await client.CallToolAsync(
            "search_code",
            new Dictionary<string, object?> { ["query"] = "S1", ["limit"] = 500 },
            cancellationToken: Ct);
        var json = McpTestSupport.ParseToolJson(clamped);
        Assert.True(json.GetProperty("items").GetArrayLength() <= 200);
        Assert.Contains(
            PageLimitHelper.MaxLimitWarning,
            json.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()));
    }

    [Fact]
    public async Task Dependencies_depth_and_edge_cap_behaviour()
    {
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsId), "deps", Ct);
        var root = await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsId), repo.Id, "Root", "App.Root", Ct);
        await KnowledgeSeeder.SeedOutgoingEdgesAsync(db, new WorkspaceId(wsId), repo.Id, root.SymbolId, 501, Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        var direct = await client.CallToolAsync(
            "get_dependencies",
            new Dictionary<string, object?> { ["symbolId"] = root.SymbolId.Value.ToString() },
            cancellationToken: Ct);
        var directJson = McpTestSupport.ParseToolJson(direct);
        Assert.All(directJson.GetProperty("items").EnumerateArray(), e => Assert.Equal(1, e.GetProperty("depth").GetInt32()));

        var badDepth = await client.CallToolAsync(
            "get_dependencies",
            new Dictionary<string, object?> { ["symbolId"] = root.SymbolId.Value.ToString(), ["depth"] = 4 },
            cancellationToken: Ct);
        Assert.True(badDepth.IsError);
        Assert.Contains("between 1 and 3", McpTestSupport.ToolText(badDepth), StringComparison.Ordinal);

        var totalEdges = 0;
        string? cursor = null;
        bool truncated = false;
        IReadOnlyList<string>? lastWarnings = null;
        do
        {
            var args = new Dictionary<string, object?>
            {
                ["symbolId"] = root.SymbolId.Value.ToString(),
                ["depth"] = 3,
                ["limit"] = 200,
            };
            if (cursor is not null)
            {
                args["cursor"] = cursor;
            }

            var page = await client.CallToolAsync("get_dependencies", args, cancellationToken: Ct);
            var deepJson = McpTestSupport.ParseToolJson(page);
            totalEdges += deepJson.GetProperty("items").GetArrayLength();
            truncated = deepJson.GetProperty("truncated").GetBoolean();
            lastWarnings = deepJson.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()!).ToList();
            cursor = deepJson.TryGetProperty("nextCursor", out var nc) && nc.ValueKind == JsonValueKind.String
                ? nc.GetString()
                : null;
        }
        while (cursor is not null);

        Assert.Equal(500, totalEdges);
        Assert.True(truncated);
        Assert.Contains(KnowledgeQueryService.EdgeCapWarning, lastWarnings);
    }

    [Fact]
    public async Task Workspace_isolation_for_symbol_lookup_and_search()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (wsB, _) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var b = await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsB), (await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsB), "secret", Ct)).Id, "SecretBee", "B.SecretBee", Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, keyA, Ct);
        var random = await client.CallToolAsync(
            "get_symbol",
            new Dictionary<string, object?> { ["symbolId"] = Guid.NewGuid().ToString() },
            cancellationToken: Ct);
        var foreign = await client.CallToolAsync(
            "get_symbol",
            new Dictionary<string, object?> { ["symbolId"] = b.SymbolId.Value.ToString() },
            cancellationToken: Ct);
        Assert.Equal(McpTestSupport.ToolText(random), McpTestSupport.ToolText(foreign));
        Assert.DoesNotContain("SecretBee", McpTestSupport.ToolText(foreign), StringComparison.Ordinal);
        Assert.DoesNotContain(b.Path, McpTestSupport.ToolText(foreign), StringComparison.Ordinal);

        var search = await client.CallToolAsync(
            "search_code",
            new Dictionary<string, object?> { ["query"] = "SecretBee" },
            cancellationToken: Ct);
        Assert.Equal(0, McpTestSupport.ParseToolJson(search).GetProperty("items").GetArrayLength());
        _ = wsA;
    }

    [Fact]
    public async Task Get_issue_context_returns_seeded_issue_and_hides_other_workspaces()
    {
        var (wsA, keyA) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        var (wsB, _) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var issues = new IssueStore(db, TimeProvider.System);
        await issues.SaveRunAsync(
            new WorkspaceId(wsA),
            "PAY",
            [RequirementTestData.Issue("PAY-1", "Ledger must balance", criteria: ["Totals match daily"])],
            RequirementTestData.Updated,
            Ct);
        await issues.SaveRunAsync(
            new WorkspaceId(wsB),
            "PAY",
            [RequirementTestData.Issue("PAY-2", "Foreign secret")],
            RequirementTestData.Updated,
            Ct);

        await using var client = await McpTestSupport.ConnectAsync(factory, keyA, Ct);
        var context = await client.CallToolAsync(
            "get_issue_context",
            new Dictionary<string, object?> { ["issueKey"] = "PAY-1" },
            cancellationToken: Ct);
        var json = McpTestSupport.ParseToolJson(context);
        Assert.Equal("PAY-1", json.GetProperty("issue").GetProperty("key").GetString());
        Assert.Equal("Totals match daily", json.GetProperty("acceptanceCriteria")[0].GetProperty("text").GetString());

        var missing = await client.CallToolAsync(
            "get_issue_context",
            new Dictionary<string, object?> { ["issueKey"] = "PAY-404" },
            cancellationToken: Ct);
        var foreign = await client.CallToolAsync(
            "get_issue_context",
            new Dictionary<string, object?> { ["issueKey"] = "PAY-2" },
            cancellationToken: Ct);
        Assert.Equal(McpTestSupport.ToolText(missing), McpTestSupport.ToolText(foreign));
        Assert.DoesNotContain("Foreign secret", McpTestSupport.ToolText(foreign), StringComparison.Ordinal);
    }
}
