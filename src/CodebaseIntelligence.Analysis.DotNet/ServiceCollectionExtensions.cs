using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.Analysis.DotNet;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDotNetAnalysis(this IServiceCollection services)
    {
        services.AddSingleton<DotNetCodeAnalyzer>();
        services.AddSingleton<ICodeAnalyzer>(sp => sp.GetRequiredService<DotNetCodeAnalyzer>());
        services.AddKeyedSingleton<ICodeAnalyzer>(SourceLanguage.CSharp, (sp, _) => sp.GetRequiredService<DotNetCodeAnalyzer>());
        return services;
    }
}
