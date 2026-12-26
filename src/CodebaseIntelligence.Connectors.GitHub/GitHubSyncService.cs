using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Connectors.GitHub;

public sealed class GitHubSyncService(
    GitHubClient client,
    IPullRequestStore store,
    ISecretStore secrets,
    TimeProvider time,
    ILogger<GitHubSyncService> logger)
{
    /// <summary>
    /// Syncs the pull requests of one source. Returns null when the source has no token (nothing is fetched).
    /// The store is called only after every request succeeded, so a failed run leaves the cursor where it was.
    /// </summary>
    public async Task<GitHubSyncResult?> SyncAsync(GitHubSource source, CancellationToken ct)
    {
        var token = await secrets.GetAsync(source.SecretName, ct);
        if (token is null)
        {
            return null;
        }

        var connection = new GitHubConnection(GitHubConnection.PublicApi, source.Owner, source.Name, token);
        var cursor = await store.GetCursorAsync(source.WorkspaceId, source.RepositoryId, ct);
        var fetched = await client.FetchPullRequestsAsync(connection, cursor, ct);

        // Even when capped the cursor is the last pull request fetched, never the end of the data: everything unfetched is newer.
        await store.SaveRunAsync(source.WorkspaceId, source.RepositoryId, fetched.PullRequests, fetched.NextCursor, time.GetUtcNow(), ct);
        var count = fetched.PullRequests.Count;
        var capped = fetched.Capped;
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Synced {Count} GitHub pull requests for repository {RepositoryId}, capped {Capped}", count, source.RepositoryId, capped);
        }

        return new GitHubSyncResult(count, capped);
    }
}

public sealed record GitHubSyncResult(int PullRequests, bool Capped);
