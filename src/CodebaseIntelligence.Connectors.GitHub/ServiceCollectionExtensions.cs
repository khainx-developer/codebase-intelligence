using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.GitHub;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGitHubConnector(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GitHubOptions>()
            .Bind(configuration.GetSection(GitHubOptions.SectionName))
            .Validate(GitHubOptions.IsValid, "GitHub limits must be positive, GitHub:PageSize at most 100 and GitHub:OverlapWindow not negative.")
            .ValidateOnStart();

        // One client for the process; PooledConnectionLifetime keeps DNS changes from going unnoticed.
        services.AddSingleton(sp => new GitHubClient(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            sp.GetRequiredService<IOptions<GitHubOptions>>(),
            sp.GetRequiredService<ILogger<GitHubClient>>()));
        services.AddScoped<GitHubSyncService>();

        return services;
    }
}
