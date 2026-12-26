using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Worker;

/// <summary>Syncs pull requests of every enabled GitHub source on the shared poll interval (ADR 0037).</summary>
public sealed class GitHubSyncWorker(
    IServiceScopeFactory scopes,
    IOptions<ChangeDetectionOptions> options,
    TimeProvider time,
    ILogger<GitHubSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("GitHub sync polling failed ({ExceptionType})", ex.GetType().Name);
            }

            await Task.Delay(options.Value.PollInterval, time, stoppingToken);
        }
    }

    public async Task RunCycleAsync(CancellationToken ct)
    {
        IReadOnlyList<GitHubSource> sources;
        await using (var listScope = scopes.CreateAsyncScope())
        {
            sources = await listScope.ServiceProvider.GetRequiredService<IGitHubSourceStore>().ListEnabledAsync(ct);
        }

        foreach (var source in sources)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var synced = await scope.ServiceProvider.GetRequiredService<GitHubSyncService>().SyncAsync(source, ct);
                if (synced is null)
                {
                    logger.LogWarning("GitHub source {GitHubSourceId} has no token stored; skipped", source.Id);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Only the type is logged: the message and stack of an HTTP failure must never be able to carry the token.
                logger.LogError("GitHub sync failed for repository {RepositoryId} ({ExceptionType})", source.RepositoryId, ex.GetType().Name);
            }
        }
    }
}
