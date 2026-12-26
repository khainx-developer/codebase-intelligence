using CodebaseIntelligence.Application.Abstractions.Git;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIngestion(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GitOptions>()
            .Bind(configuration.GetSection(GitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<IngestionOptions>()
            .Bind(configuration.GetSection(IngestionOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<IngestionOptions>, IngestionOptionsValidator>();

        services.AddOptions<ChangeDetectionOptions>()
            .Bind(configuration.GetSection(ChangeDetectionOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ChangeDetectionOptions>, ChangeDetectionOptionsValidator>();
        services.AddScoped<GitChangeDetectionService>();

        services.AddSingleton<IGitConnector, GitCliConnector>();
        services.AddScoped<IngestionPipeline>();

        return services;
    }
}
