using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Worker;

internal sealed class JiraSyncWorker(
    IServiceScopeFactory scopes,
    IOptions<JiraOptions> options,
    TimeProvider time,
    ILogger<JiraSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var jira = options.Value;
        if (!jira.Enabled)
        {
            return;
        }

        var workspace = new WorkspaceId(Guid.Parse(jira.WorkspaceId));
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var projectKey in jira.ProjectKeys)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var sync = scope.ServiceProvider.GetRequiredService<JiraSyncService>();
                    await sync.SyncProjectAsync(workspace, projectKey, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Jira sync failed for project {ProjectKey}", projectKey);
                }
            }

            await Task.Delay(Interval, time, stoppingToken);
        }
    }
}
