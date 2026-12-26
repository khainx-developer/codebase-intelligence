using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Worker;

/// <summary>Every repository of every workspace; the worker runs outside any request, so no workspace scopes the read.</summary>
public interface IPolledRepositorySource
{
    Task<IReadOnlyList<Repository>> ListAllAsync(CancellationToken ct);
}

internal sealed class DbPolledRepositorySource(AppDbContext db) : IPolledRepositorySource
{
    public async Task<IReadOnlyList<Repository>> ListAllAsync(CancellationToken ct) =>
        await db.Repositories.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.CreatedAt).ToListAsync(ct);
}

/// <summary>Runs git change detection for every repository on <see cref="ChangeDetectionOptions.PollInterval"/>.</summary>
public sealed class GitChangePollingWorker(
    IServiceScopeFactory scopes,
    IOptions<ChangeDetectionOptions> options,
    TimeProvider time,
    ILogger<GitChangePollingWorker> logger) : BackgroundService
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
                logger.LogError("Git change polling failed ({ExceptionType})", ex.GetType().Name);
            }

            await Task.Delay(options.Value.PollInterval, time, stoppingToken);
        }
    }

    public async Task RunCycleAsync(CancellationToken ct)
    {
        IReadOnlyList<Repository> repositories;
        await using (var listScope = scopes.CreateAsyncScope())
        {
            repositories = await listScope.ServiceProvider.GetRequiredService<IPolledRepositorySource>().ListAllAsync(ct);
        }

        foreach (var repository in repositories)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GitChangeDetectionService>().DetectAsync(repository, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The exception object is not logged: git errors can echo a remote URL that carries credentials.
                logger.LogError("Git change detection failed for repository {RepositoryId} ({ExceptionType})", repository.Id, ex.GetType().Name);
            }
        }
    }
}
