using System.Text.Json;
using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Audit;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.IntegrationTests;

public sealed partial class McpAuditTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Six_tool_calls_write_six_audit_rows()
    {
        var fixedTime = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(fixedTime));
            }));
        var (wsId, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, new WorkspaceId(wsId), "r1", Ct);
        var symbol = await KnowledgeSeeder.SeedSymbolAsync(db, new WorkspaceId(wsId), repo.Id, "AuditType", "Tests.AuditType", Ct);

        await using var client = await McpTestSupport.ConnectAsync(host, key, Ct);
        await client.CallToolAsync("list_repositories", new Dictionary<string, object?>(), cancellationToken: Ct);
        await client.CallToolAsync("search_code", new Dictionary<string, object?> { ["query"] = "AuditType" }, cancellationToken: Ct);
        await client.CallToolAsync("get_symbol", new Dictionary<string, object?> { ["symbolId"] = symbol.SymbolId.Value.ToString() }, cancellationToken: Ct);
        await client.CallToolAsync("get_dependencies", new Dictionary<string, object?> { ["symbolId"] = symbol.SymbolId.Value.ToString() }, cancellationToken: Ct);
        await client.CallToolAsync(
            "get_knowledge_context",
            new Dictionary<string, object?> { ["question"] = "AuditType overview", ["tokenBudget"] = 500 },
            cancellationToken: Ct);
        await client.CallToolAsync("get_architecture", new Dictionary<string, object?>(), cancellationToken: Ct);

        var rows = await db.ToolCallAudits.IgnoreQueryFilters()
            .Where(a => a.WorkspaceId == new WorkspaceId(wsId))
            .ToListAsync(Ct);
        Assert.Equal(6, rows.Count);
        Assert.Equal(6, rows.Select(r => r.ToolName).Distinct().Count());
        var contextAudit = rows.Single(r => r.ToolName == "get_knowledge_context");
        Assert.Contains("tokenBudget", contextAudit.ArgumentsJson, StringComparison.Ordinal);
        Assert.Contains("AuditType overview", contextAudit.ArgumentsJson, StringComparison.Ordinal);
        Assert.All(rows, r => Assert.Equal(fixedTime, r.OccurredAt));
        Assert.All(rows, r => Assert.True(r.DurationMs >= 0));
    }

    [Fact]
    public async Task Audit_arguments_redact_workspace_keys()
    {
        var keyPayload = "ci_abcd1234_" + new string('A', 43);
        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var client = await McpTestSupport.ConnectAsync(factory, key, Ct);
        await client.CallToolAsync(
            "search_code",
            new Dictionary<string, object?> { ["query"] = $"{keyPayload} needle" },
            cancellationToken: Ct);

        await using var scope = factory.Services.CreateAsyncScope();
        var json = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ToolCallAudits.IgnoreQueryFilters()
            .OrderByDescending(a => a.OccurredAt)
            .Select(a => a.ArgumentsJson)
            .FirstAsync(Ct);
        Assert.Contains("[REDACTED]", json, StringComparison.Ordinal);
        Assert.DoesNotMatch(KeyRegex(), json);
        Assert.DoesNotContain(key, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Audit_failure_is_fail_open()
    {
        var capture = new LogCapture();
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAuditLog>();
                services.AddScoped<IAuditLog, ThrowingAuditLog>();
                services.AddSingleton<LogCapture>(_ => capture);
                services.AddLogging(lb => lb.AddProvider(capture));
            }));

        var (_, key) = await factory.CreateWorkspaceWithKeyAsync(Ct);
        await using var client = await McpTestSupport.ConnectAsync(host, key, Ct);
        var result = await client.CallToolAsync("list_repositories", new Dictionary<string, object?>(), cancellationToken: Ct);
        Assert.NotEqual(true, result.IsError);
        Assert.Contains("list_repositories", string.Join(' ', capture.Lines), StringComparison.Ordinal);
        Assert.Contains(nameof(IOException), string.Join(' ', capture.Lines), StringComparison.Ordinal);
        Assert.DoesNotContain(key, string.Join(' ', capture.Lines), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"ci_[a-z0-9]{8}_[A-Za-z0-9_-]{43}")]
    private static partial Regex KeyRegex();

    private sealed class ThrowingAuditLog : IAuditLog
    {
        public Task WriteAsync(ToolCallAuditEntry entry, CancellationToken ct) =>
            throw new IOException("audit unavailable");
    }

    private sealed class LogCapture : ILoggerProvider
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(Lines);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(List<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Add(formatter(state, exception));
        }
    }
}
