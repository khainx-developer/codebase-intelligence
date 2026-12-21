using CodebaseIntelligence.Application.Abstractions.Jira;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Connectors.Jira;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJiraConnector(this IServiceCollection services)
    {
        // One client for the process; PooledConnectionLifetime keeps DNS changes from going unnoticed (ADR 0024).
        services.AddSingleton(sp => new JiraClient(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<JiraClient>>()));
        services.AddSingleton<IssueNormalizer>();
        services.AddScoped<JiraSyncService>();

        return services;
    }
}
