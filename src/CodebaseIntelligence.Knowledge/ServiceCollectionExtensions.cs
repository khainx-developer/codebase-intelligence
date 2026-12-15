using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using CodebaseIntelligence.Knowledge.Indexing;
using CodebaseIntelligence.Knowledge.Redaction;
using CodebaseIntelligence.Knowledge.Summaries;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Knowledge;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKnowledge(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmbeddingOptions>()
            .Bind(configuration.GetSection(EmbeddingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ChunkingOptions>()
            .Bind(configuration.GetSection(ChunkingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ISecretRedactor, SecretRedactor>();
        services.AddSingleton<IEmbeddingProvider>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<EmbeddingOptions>>().Value;
            IEmbeddingProvider provider = opts.Provider.Equals("openai", StringComparison.OrdinalIgnoreCase)
                && opts.OpenAiCompatible.Enabled
                ? new OpenAiCompatibleEmbeddingProvider(new HttpClient(), opts.OpenAiCompatible, sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<OpenAiCompatibleEmbeddingProvider>>())
                : new HashingEmbeddingProvider();
            if (provider.Dimension != EmbeddingOptions.RequiredDimension)
            {
                throw new InvalidOperationException($"Embedding provider dimension must be {EmbeddingOptions.RequiredDimension}.");
            }

            return provider;
        });

        services.AddSingleton<ISummaryGenerator, ExtractiveSummaryGenerator>();
        services.AddSingleton<ISummaryDraftValidator, SummaryDraftValidator>();
        services.AddScoped<KnowledgeIndexer>();
        return services;
    }
}
