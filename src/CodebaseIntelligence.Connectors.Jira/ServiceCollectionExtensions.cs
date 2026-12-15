using CodebaseIntelligence.Application.Abstractions.Jira;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Jira;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJiraConnector(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JiraOptions>()
            .Bind(configuration.GetSection(JiraOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JiraOptions>, JiraOptionsValidator>();

        // One client for the process; PooledConnectionLifetime keeps DNS changes from going unnoticed (ADR 0024).
        services.AddSingleton(sp => new JiraClient(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            sp.GetRequiredService<IOptions<JiraOptions>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<JiraClient>>()));
        services.AddSingleton<IssueNormalizer>();
        services.AddScoped<JiraSyncService>();

        return services;
    }
}
