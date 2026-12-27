using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Worker;

internal sealed class EmbeddingBackfillWorker(
    IServiceScopeFactory scopes,
    IOptions<EmbeddingBackfillOptions> options,
    TimeProvider time,
    ILogger<EmbeddingBackfillWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Embedding backfill is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (EmbeddingUnavailableException ex)
            {
                logger.LogWarning(ex, "Embedding server unavailable; the backfill retries on the next poll");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Embedding backfill poll failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), time, stoppingToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        await using var pollScope = scopes.CreateAsyncScope();
        var store = pollScope.ServiceProvider.GetRequiredService<IKnowledgeIndexStore>();
        var provider = pollScope.ServiceProvider.GetRequiredService<IEmbeddingProvider>();
        var repos = await store.FindRepositoriesNeedingEmbeddingAsync(provider.Model, ct);
        foreach (var repoId in repos)
        {
            await using var scope = scopes.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<ChunkEmbeddingService>();
            await service.EmbedMissingAsync(repoId, ct);
        }
    }
}
