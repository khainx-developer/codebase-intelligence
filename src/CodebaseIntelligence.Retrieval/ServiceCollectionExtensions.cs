using CodebaseIntelligence.Application.Abstractions.Retrieval;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.Retrieval;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRetrieval(this IServiceCollection services)
    {
        services.AddScoped<HybridRetriever>();
        services.AddScoped<IKnowledgeContextService, KnowledgeContextService>();
        services.AddScoped<IArchitectureService, ArchitectureService>();
        return services;
    }
}
