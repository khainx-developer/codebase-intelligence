using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.GitHub;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.GitHub;

/// <summary>Read-only GitHub REST client: GET requests only, over a single long-lived <see cref="HttpClient"/> (ADR 0037).</summary>
public sealed class GitHubClient(HttpClient http, IOptions<GitHubOptions> options, ILogger<GitHubClient> logger)
{
    /// <summary>
    /// Fetches pull requests oldest update first, from page 1, dropping those older than <paramref name="cursor"/> minus the overlap window
    /// (GitHub's pulls endpoint has no <c>since</c>). Completion comes only from GitHub's own signal (an empty page or no <c>rel="next"</c> link),
    /// never from a short page, because a cap can cut a page short.
    /// Any non-success status throws <see cref="GitHubApiException"/>, so a failed run stores nothing.
    /// </summary>
    public async Task<PullRequestFetchResult> FetchPullRequestsAsync(
        GitHubConnection connection,
        DateTimeOffset? cursor,
        CancellationToken ct)
    {
        var limits = options.Value;
        DateTimeOffset? effectiveFrom = cursor is { } c ? c - limits.OverlapWindow : null;
        var snapshots = new List<PullRequestSnapshot>();
        var capped = false;
        var countedPages = 0;

        // The pulls endpoint has no `since`, so pages that only repeat stored data must be re-read every run. Re-reading them must not use
        // the page budget, or the sync would stall once the cursor passes MaxPages * PageSize pull requests. Only pages with newer items count.
        for (var page = 1; ; page++)
        {
            var (doc, hasNext) = await GetPageAsync(connection, $"pulls?state=all&sort=updated&direction=asc&per_page={limits.PageSize}&page={page}", ct);
            using (doc)
            {
                var items = doc.RootElement.ValueKind == JsonValueKind.Array
                    ? doc.RootElement.EnumerateArray().OrderBy(i => ReadTime(i, "updated_at")).ThenBy(i => i.GetProperty("number").GetInt32()).ToList()
                    : [];
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Fetched GitHub pull request page {Page} with {Count} items for {Owner}/{Name}", page, items.Count, connection.Owner, connection.Name);
                }

                if (items.Count == 0)
                {
                    break;
                }

                var freePage = cursor is { } known && !items.Any(i => ReadTime(i, "updated_at") > known);
                if (!freePage)
                {
                    countedPages++;
                }

                var stoppedAtCap = false;
                foreach (var item in items)
                {
                    if (effectiveFrom is { } from && ReadTime(item, "updated_at") < from)
                    {
                        continue;
                    }

                    if (snapshots.Count >= limits.MaxPullRequestsPerRun)
                    {
                        stoppedAtCap = true;
                        break;
                    }

                    var number = item.GetProperty("number").GetInt32();
                    var shas = await GetCommitShasAsync(connection, number, ct);
                    snapshots.Add(Map(item, shas, limits.MaxBodyLength));
                }

                if (stoppedAtCap || (hasNext && snapshots.Count >= limits.MaxPullRequestsPerRun))
                {
                    capped = true;
                    break;
                }
            }

            if (!hasNext)
            {
                break;
            }

            if (countedPages >= limits.MaxPages)
            {
                capped = true;
                break;
            }
        }

        if (capped)
        {
            logger.LogWarning("GitHub pull request fetch for {Owner}/{Name} stopped at a cap with {Count} pull requests; newer updates are left for later runs", connection.Owner, connection.Name, snapshots.Count);
        }

        return new PullRequestFetchResult(snapshots, capped, snapshots.Count > 0 ? snapshots.Max(s => s.UpdatedAt) : null);
    }

    private async Task<IReadOnlyList<string>> GetCommitShasAsync(GitHubConnection connection, int number, CancellationToken ct)
    {
        var limits = options.Value;
        var shas = new List<string>();
        for (var page = 1; shas.Count < limits.MaxCommitsPerPullRequest; page++)
        {
            using var doc = await GetAsync(connection, $"pulls/{number.ToString(CultureInfo.InvariantCulture)}/commits?per_page={limits.PageSize}&page={page}", ct);
            var count = 0;
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var commit in doc.RootElement.EnumerateArray())
                {
                    count++;
                    if (shas.Count < limits.MaxCommitsPerPullRequest && commit.TryGetProperty("sha", out var sha) && sha.GetString() is { } value)
                    {
                        shas.Add(value);
                    }
                }
            }

            if (count < limits.PageSize)
            {
                break;
            }
        }

        return shas;
    }

    private async Task<JsonDocument> GetAsync(GitHubConnection connection, string relativePath, CancellationToken ct) =>
        (await GetPageAsync(connection, relativePath, ct)).Document;

    private async Task<(JsonDocument Document, bool HasNext)> GetPageAsync(GitHubConnection connection, string relativePath, CancellationToken ct)
    {
        var baseUrl = connection.BaseUrl.AbsoluteUri.TrimEnd('/') + "/";
        var uri = new Uri($"{baseUrl}repos/{Uri.EscapeDataString(connection.Owner)}/{Uri.EscapeDataString(connection.Name)}/{relativePath}");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("CodebaseIntelligence", "1.0"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            // 401, 403 and 429 are the credential and rate-limit failures; the body is never read, so it cannot reach a log.
            throw new GitHubApiException((int)response.StatusCode);
        }

        var hasNext = response.Headers.TryGetValues("Link", out var links)
            && links.Any(l => l.Contains("rel=\"next\"", StringComparison.Ordinal));
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        return (await JsonDocument.ParseAsync(body, cancellationToken: ct), hasNext);
    }

    private static PullRequestSnapshot Map(JsonElement item, IReadOnlyList<string> commitShas, int maxBodyLength)
    {
        var body = item.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
        var author = item.TryGetProperty("user", out var user) && user.ValueKind == JsonValueKind.Object && user.TryGetProperty("login", out var login)
            ? login.GetString() ?? "ghost"
            : "ghost";
        var merged = item.TryGetProperty("merged_at", out var m) && m.ValueKind == JsonValueKind.String ? m.GetDateTimeOffset() : (DateTimeOffset?)null;
        var head = item.GetProperty("head");
        return new PullRequestSnapshot(
            item.GetProperty("number").GetInt32(),
            item.GetProperty("title").GetString() ?? string.Empty,
            Truncate(body, maxBodyLength),
            item.GetProperty("state").GetString() ?? string.Empty,
            author,
            item.GetProperty("base").GetProperty("ref").GetString() ?? string.Empty,
            head.GetProperty("ref").GetString() ?? string.Empty,
            head.GetProperty("sha").GetString() ?? string.Empty,
            merged,
            ReadTime(item, "created_at"),
            ReadTime(item, "updated_at"),
            item.GetProperty("html_url").GetString() ?? string.Empty,
            commitShas);
    }

    private static DateTimeOffset ReadTime(JsonElement item, string name) => item.GetProperty(name).GetDateTimeOffset();

    private static string? Truncate(string? text, int max)
    {
        if (text is null || text.Length <= max)
        {
            return text;
        }

        // Do not cut a surrogate pair in half.
        var length = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..length];
    }
}
