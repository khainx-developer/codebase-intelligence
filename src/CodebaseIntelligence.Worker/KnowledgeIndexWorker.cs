using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Indexing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Worker;

internal sealed class KnowledgeIndexWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<KnowledgeIndexWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pollScope = scopes.CreateAsyncScope();
                var store = pollScope.ServiceProvider.GetRequiredService<IKnowledgeIndexStore>();
                var repos = await store.FindRepositoriesNeedingIndexAsync(stoppingToken);
                foreach (var repo in repos)
                {
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var indexer = scope.ServiceProvider.GetRequiredService<KnowledgeIndexer>();
                        await indexer.IndexRepositoryAsync(repo, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(ex, "Knowledge indexing failed for repository {RepositoryId}", repo.RepositoryId);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Knowledge index polling failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(15), time, stoppingToken);
        }
    }
}
