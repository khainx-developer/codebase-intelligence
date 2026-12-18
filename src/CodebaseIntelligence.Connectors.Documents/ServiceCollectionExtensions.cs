using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Documents;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDocumentConnector(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DocumentOptions>()
            .Bind(configuration.GetSection(DocumentOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DocumentOptions>, DocumentOptionsValidator>();
        services.AddSingleton<MarkdownFileScanner>();
        services.AddScoped<DocumentIngestionService>();

        return services;
    }
}
