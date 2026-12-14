using CodebaseIntelligence.Analysis.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Analysis.TypeScript;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTypeScriptAnalysis(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TypeScriptAnalyzerOptions>()
            .Bind(configuration.GetSection(TypeScriptAnalyzerOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<TypeScriptAnalyzerOptions>, TypeScriptAnalyzerOptionsValidator>();
        services.AddSingleton<NodeProcessRunner>();
        services.AddSingleton<ICodeAnalyzer, TypeScriptCodeAnalyzer>();

        return services;
    }
}
