using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Jira;

/// <summary>Jira Cloud REST v3 over a single long-lived <see cref="HttpClient"/> (ADR 0024).</summary>
internal sealed class JiraClient(
    HttpClient http,
    IOptions<JiraOptions> options,
    TimeProvider time,
    ILogger<JiraClient> logger,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    internal const int MaxAttempts = 3;
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);
    private const int PageSize = 100;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? ((d, ct) => Task.Delay(d, time, ct));

    public async IAsyncEnumerable<JsonElement> SearchAsync(string jql, [EnumeratorCancellation] CancellationToken ct)
    {
        var o = options.Value;
        var fields = string.Join(',', "summary", "description", "issuetype", "status", "project", "updated", "parent", "issuelinks", "comment", o.AcceptanceCriteriaFieldId);
        string? pageToken = null;
        var page = 0;
        do
        {
            var query = new StringBuilder($"rest/api/3/search/jql?maxResults={PageSize}&fields={Uri.EscapeDataString(fields)}&jql={Uri.EscapeDataString(jql)}");
            if (pageToken is not null)
            {
                query.Append("&nextPageToken=").Append(Uri.EscapeDataString(pageToken));
            }

            using var doc = await GetAsync(query.ToString(), ct);
            var root = doc.RootElement;
            var count = 0;
            if (root.TryGetProperty("issues", out var issues) && issues.ValueKind == JsonValueKind.Array)
            {
                foreach (var issue in issues.EnumerateArray())
                {
                    count++;
                    yield return issue.Clone();
                }
            }

            page++;
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Fetched Jira search page {Page} with {Count} issues", page, count);
            }

            var isLast = root.TryGetProperty("isLast", out var last) && last.ValueKind == JsonValueKind.True;
            pageToken = !isLast && root.TryGetProperty("nextPageToken", out var next) && next.ValueKind == JsonValueKind.String
                ? next.GetString()
                : null;
        }
        while (pageToken is not null);
    }

    public async Task<IReadOnlyList<JsonElement>> GetCommentsAsync(string key, CancellationToken ct)
    {
        var comments = new List<JsonElement>();
        var startAt = 0;
        while (true)
        {
            using var doc = await GetAsync($"rest/api/3/issue/{Uri.EscapeDataString(key)}/comment?startAt={startAt}&maxResults={PageSize}", ct);
            var root = doc.RootElement;
            var pageCount = 0;
            if (root.TryGetProperty("comments", out var page) && page.ValueKind == JsonValueKind.Array)
            {
                foreach (var comment in page.EnumerateArray())
                {
                    pageCount++;
                    comments.Add(comment.Clone());
                }
            }

            var total = root.TryGetProperty("total", out var t) && t.TryGetInt32(out var n) ? n : comments.Count;
            startAt += pageCount;
            if (pageCount == 0 || startAt >= total)
            {
                return comments;
            }
        }
    }

    private async Task<JsonDocument> GetAsync(string relativeUrl, CancellationToken ct)
    {
        var o = options.Value;
        var uri = new Uri(new Uri(o.SiteUrl.TrimEnd('/') + "/"), relativeUrl);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.Email}:{o.ApiToken}"));

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
            var status = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                await using var body = await response.Content.ReadAsStreamAsync(ct);
                return await JsonDocument.ParseAsync(body, cancellationToken: ct);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new JiraAuthException(status);
            }

            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || status >= 500;
            if (!retryable || attempt >= MaxAttempts)
            {
                throw new JiraApiException(status, $"Jira request failed with HTTP {status} after {attempt} attempt(s).");
            }

            var wait = RetryDelay(response, attempt);
            logger.LogWarning("Jira returned HTTP {Status}; retrying in {Delay} (attempt {Attempt} of {Max})", status, wait, attempt, MaxAttempts);
            await _delay(wait, ct);
        }
    }

    private static TimeSpan RetryDelay(HttpResponseMessage response, int attempt)
    {
        var wait = response.Headers.RetryAfter?.Delta
                   ?? TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
        return wait > MaxRetryDelay ? MaxRetryDelay : wait;
    }
}
