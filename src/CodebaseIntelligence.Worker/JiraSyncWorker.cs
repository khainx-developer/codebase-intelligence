using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Worker;

/// <summary>Syncs every enabled Jira source, each with its own credentials (ADR 0035).</summary>
internal sealed class JiraSyncWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<JiraSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await SyncEnabledSourcesAsync(stoppingToken);
            await Task.Delay(Interval, time, stoppingToken);
        }
    }

    private async Task SyncEnabledSourcesAsync(CancellationToken ct)
    {
        List<JiraSource> sources;
        await using (var scope = scopes.CreateAsyncScope())
        {
            sources = (await scope.ServiceProvider.GetRequiredService<IJiraSourceStore>().ListEnabledAsync(ct)).ToList();
        }

        foreach (var source in sources)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var token = await scope.ServiceProvider.GetRequiredService<ISecretStore>().GetAsync(source.SecretName, ct);
                if (token is null)
                {
                    logger.LogWarning("Jira source {JiraSourceId} has no token stored; skipped", source.Id);
                    continue;
                }

                var sync = scope.ServiceProvider.GetRequiredService<JiraSyncService>();
                await sync.SyncProjectAsync(
                    source.WorkspaceId,
                    source.ProjectKey,
                    new JiraConnection(source.SiteUrl, source.Email, token),
                    source.AcceptanceCriteriaFieldId,
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Jira sync failed for source {JiraSourceId} project {ProjectKey}", source.Id, source.ProjectKey);
            }
        }
    }
}
