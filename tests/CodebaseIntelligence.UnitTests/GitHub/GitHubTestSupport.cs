using System.Net;
using System.Text.Json;
using System.Web;
using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.UnitTests.Jira;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.GitHub;

internal static class GitHubFixtures
{
    public const string Token = "test-pat-not-real";
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public static DateTimeOffset Updated(int hours) => T0.AddHours(hours);

    public static GitHubConnection Connection() => new(GitHubConnection.PublicApi, "acme", "shop", Token);

    public static string Pull(int number, DateTimeOffset updated, string? body = "Body", string? login = "ada", string? mergedAt = null) =>
        JsonSerializer.Serialize(new
        {
            number,
            title = "PR " + number,
            state = mergedAt is null ? "open" : "closed",
            body,
            user = login is null ? null : new { login },
            @base = new { @ref = "main" },
            head = new { @ref = "feature/" + number, sha = "head" + number },
            merged_at = mergedAt,
            created_at = T0,
            updated_at = updated,
            html_url = $"https://github.com/acme/shop/pull/{number}",
        });

    public static string Array(IEnumerable<string> items) => "[" + string.Join(',', items) + "]";

    public static string Commits(IEnumerable<string> shas) => Array(shas.Select(s => JsonSerializer.Serialize(new { sha = s })));

    public static IOptions<GitHubOptions> Limits(GitHubOptions? options = null) => Options.Create(options ?? new GitHubOptions());
}

/// <summary>The kind of GitHub request a test handler is answering: a pulls page, or the commits of one pull request.</summary>
internal sealed record GitHubRoute(bool IsPulls, int Number, int Page);

internal static class GitHubApi
{
    public static StubHandler Handler(Func<GitHubRoute, HttpResponseMessage> respond) =>
        new(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            var page = int.Parse(query["page"] ?? "1", System.Globalization.CultureInfo.InvariantCulture);
            var commits = System.Text.RegularExpressions.Regex.Match(path, @"/pulls/(\d+)/commits$");
            return respond(commits.Success
                ? new GitHubRoute(false, int.Parse(commits.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), page)
                : new GitHubRoute(true, 0, page));
        });

    public static HttpResponseMessage Ok(string json) => StubHandler.Json(json);

    /// <summary>A page response; GitHub signals more pages with a <c>rel="next"</c> Link header.</summary>
    public static HttpResponseMessage Page(string json, bool hasNext)
    {
        var response = StubHandler.Json(json);
        if (hasNext)
        {
            response.Headers.TryAddWithoutValidation("Link", "<https://api.github.com/repositories/1/pulls?page=2>; rel=\"next\", <https://api.github.com/repositories/1/pulls?page=9>; rel=\"last\"");
        }

        return response;
    }

    /// <summary>Serves <paramref name="data"/> (ascending by update) in pages the way GitHub does, with a next link while more pages remain.</summary>
    public static StubHandler Serve(IReadOnlyList<(int Number, DateTimeOffset Updated)> data, int pageSize) =>
        Handler(r => r.IsPulls
            ? Page(
                GitHubFixtures.Array(data.Skip((r.Page - 1) * pageSize).Take(pageSize).Select(d => GitHubFixtures.Pull(d.Number, d.Updated))),
                r.Page * pageSize < data.Count)
            : Ok("[]"));

    public static HttpResponseMessage Status(HttpStatusCode status) => StubHandler.Json("{\"message\":\"echo " + GitHubFixtures.Token + "\"}", status);

    public static GitHubClient Client(StubHandler handler, GitHubOptions? options = null, CapturedLogs? logs = null) =>
        new(new HttpClient(handler), GitHubFixtures.Limits(options), new CapturingLogger<GitHubClient>(logs ?? new CapturedLogs()));
}

internal sealed class FakePullRequestStore : IPullRequestStore
{
    public DateTimeOffset? Cursor { get; set; }
    public int SaveCalls { get; private set; }
    public List<PullRequestSnapshot> Saved { get; } = [];
    public DateTimeOffset? LastCompletedAt { get; private set; }
    public DateTimeOffset? LastNewCursor { get; private set; }

    public Task<DateTimeOffset?> GetCursorAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        Task.FromResult(Cursor);

    public Task SaveRunAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<PullRequestSnapshot> prs,
        DateTimeOffset? newCursor,
        DateTimeOffset completedAt,
        CancellationToken ct)
    {
        SaveCalls++;
        Saved.AddRange(prs);
        LastNewCursor = newCursor;
        // Mirrors the real store's monotonic rule so the fake never moves backward either.
        if (newCursor is { } next && (Cursor is not { } current || next > current))
        {
            Cursor = next;
        }

        LastCompletedAt = completedAt;
        return Task.CompletedTask;
    }
}

internal sealed class FakeSecretStore : ISecretStore
{
    public Dictionary<string, string> Values { get; } = [];

    public Task SetAsync(string name, string value, CancellationToken ct)
    {
        Values[name] = value;
        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string name, CancellationToken ct) => Task.FromResult(Values.GetValueOrDefault(name));

    public Task<bool> ExistsAsync(string name, CancellationToken ct) => Task.FromResult(Values.ContainsKey(name));

    public Task<bool> DeleteAsync(string name, CancellationToken ct) => Task.FromResult(Values.Remove(name));
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
