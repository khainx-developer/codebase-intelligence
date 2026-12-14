using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
        services.AddKeyedSingleton<ICodeAnalyzer>(SourceLanguage.TypeScript, (sp, _) =>
            new TypeScriptCodeAnalyzer(
                sp.GetRequiredService<NodeProcessRunner>(),
                sp.GetRequiredService<IOptions<TypeScriptAnalyzerOptions>>(),
                sp.GetRequiredService<ILogger<TypeScriptCodeAnalyzer>>()));

        return services;
    }
}
