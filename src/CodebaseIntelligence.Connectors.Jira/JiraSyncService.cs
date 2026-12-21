using System.Globalization;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Jira;

internal sealed class JiraSyncService(
    JiraClient client,
    IssueNormalizer normalizer,
    IIssueStore store,
    TimeProvider time,
    ILogger<JiraSyncService> logger)
{
    // JQL compares at minute precision, so the window re-reads the last minutes; the upsert makes the repeat harmless.
    internal static readonly TimeSpan CheckpointOverlap = TimeSpan.FromMinutes(5);

    /// <summary>Syncs one project of one Jira source with that source's credentials and acceptance-criteria field.</summary>
    public async Task SyncProjectAsync(
        WorkspaceId workspace,
        string projectKey,
        JiraConnection connection,
        string acceptanceCriteriaFieldId,
        CancellationToken ct)
    {
        var previous = await store.GetCheckpointAsync(workspace, projectKey, ct);
        var jql = BuildJql(projectKey, previous);

        // Everything is held in memory and stored in one transaction, so a failure mid-fetch persists nothing.
        var snapshots = new List<IssueSnapshot>();
        await foreach (var raw in client.SearchAsync(connection, acceptanceCriteriaFieldId, jql, ct))
        {
            ct.ThrowIfCancellationRequested();
            JsonElement? extraComments = null;
            if (HasIncompleteComments(raw))
            {
                var key = raw.GetProperty("key").GetString()!;
                extraComments = JsonSerializer.SerializeToElement(await client.GetCommentsAsync(connection, key, ct));
            }

            snapshots.Add(normalizer.Normalize(raw, connection.SiteUrl, acceptanceCriteriaFieldId, extraComments));
        }

        var newCheckpoint = snapshots.Count > 0
            ? snapshots.Max(s => s.Updated)
            : previous ?? time.GetUtcNow();
        await store.SaveRunAsync(workspace, projectKey, snapshots, newCheckpoint, ct);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Synced {Count} Jira issues for project {ProjectKey}", snapshots.Count, projectKey);
        }
    }

    internal static string BuildJql(string projectKey, DateTimeOffset? checkpoint)
    {
        var jql = $"project = \"{projectKey.Replace("\"", string.Empty, StringComparison.Ordinal)}\"";
        if (checkpoint is { } c)
        {
            var from = (c - CheckpointOverlap).UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            jql += $" AND updated >= \"{from}\"";
        }

        return jql + " ORDER BY updated ASC";
    }

    private static bool HasIncompleteComments(JsonElement issue) =>
        issue.TryGetProperty("fields", out var f)
        && f.TryGetProperty("comment", out var c)
        && c.TryGetProperty("total", out var total) && total.TryGetInt32(out var t)
        && (!c.TryGetProperty("comments", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() < t);
}
