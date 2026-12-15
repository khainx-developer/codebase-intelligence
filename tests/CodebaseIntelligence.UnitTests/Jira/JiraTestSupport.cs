using System.Net;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Jira;

internal static class JiraFixtures
{
    public const string FieldId = "customfield_10042";
    public const string Token = "tok-SECRET-0123456789";

    public static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Jira", name));

    public static JsonElement Json(string name) => JsonDocument.Parse(Read(name)).RootElement.Clone();

    public static JiraOptions Options() => new()
    {
        Enabled = true,
        SiteUrl = "https://example.atlassian.net",
        Email = "a@b.c",
        ApiToken = Token,
        ProjectKeys = ["PAY"],
        AcceptanceCriteriaFieldId = FieldId,
        WorkspaceId = Guid.NewGuid().ToString(),
    };
}

internal sealed class CapturedLogs
{
    private readonly List<string> _lines = [];
    public IReadOnlyList<string> Lines => _lines;
    public void Add(string line) => _lines.Add(line);
}

internal sealed class CapturingLogger<T>(CapturedLogs logs) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        logs.Add($"{logLevel}: {formatter(state, exception)} {exception}");
}

/// <summary>Answers requests from a function and records every request that arrived.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

internal sealed class FakeIssueStore : IIssueStore
{
    public DateTimeOffset? Checkpoint { get; set; }
    public int SaveCalls { get; private set; }
    public List<IssueSnapshot> Saved { get; } = [];

    public Task<DateTimeOffset?> GetCheckpointAsync(WorkspaceId workspace, string projectKey, CancellationToken ct) =>
        Task.FromResult(Checkpoint);

    public Task SaveRunAsync(WorkspaceId workspace, string projectKey, IReadOnlyList<IssueSnapshot> issues, DateTimeOffset newCheckpoint, CancellationToken ct)
    {
        SaveCalls++;
        Saved.AddRange(issues);
        Checkpoint = newCheckpoint;
        return Task.CompletedTask;
    }
}

internal sealed class JiraHarness
{
    public JiraHarness(StubHandler handler, FakeIssueStore? store = null, JiraOptions? options = null)
    {
        Handler = handler;
        Store = store ?? new FakeIssueStore();
        Options = options ?? JiraFixtures.Options();
        var opts = Microsoft.Extensions.Options.Options.Create(Options);
        Client = new JiraClient(new HttpClient(handler), opts, TimeProvider.System, new CapturingLogger<JiraClient>(Logs), (d, _) =>
        {
            Delays.Add(d);
            return Task.CompletedTask;
        });
        Service = new JiraSyncService(
            Client,
            new IssueNormalizer(new CapturingLogger<IssueNormalizer>(Logs)),
            Store,
            opts,
            TimeProvider.System,
            new CapturingLogger<JiraSyncService>(Logs));
    }

    public StubHandler Handler { get; }
    public FakeIssueStore Store { get; }
    public JiraOptions Options { get; }
    public CapturedLogs Logs { get; } = new();
    public List<TimeSpan> Delays { get; } = [];
    public JiraClient Client { get; }
    public JiraSyncService Service { get; }

    public Task RunAsync() => Service.SyncProjectAsync(new WorkspaceId(Guid.NewGuid()), "PAY", TestContext.Current.CancellationToken);
}
