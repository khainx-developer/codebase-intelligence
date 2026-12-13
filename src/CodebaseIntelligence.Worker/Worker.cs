using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Worker;

public sealed class IngestionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<IngestionOptions> options,
    ILogger<IngestionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IIngestionStore>();
            var pipeline = scope.ServiceProvider.GetRequiredService<IngestionPipeline>();

            var job = await store.ClaimNextAsync(
                options.Value.LeaseTimeout,
                options.Value.MaxAttempts,
                stoppingToken);

            if (job is null)
            {
                await Task.Delay(options.Value.PollInterval, stoppingToken);
                continue;
            }

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Processing ingestion job {JobId}", job.JobId);
            }
            await pipeline.RunAsync(job, stoppingToken);
        }
    }
}
