using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using CodebaseIntelligence.Knowledge.Indexing;
using CodebaseIntelligence.Knowledge.Redaction;
using CodebaseIntelligence.Knowledge.Summaries;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
        services.AddSingleton<IValidateOptions<EmbeddingOptions>, EmbeddingOptionsValidator>();
        services.AddOptions<ChunkingOptions>()
            .Bind(configuration.GetSection(ChunkingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ISecretRedactor, SecretRedactor>();
        services.AddSingleton<IEmbeddingProvider>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<EmbeddingOptions>>().Value;
            IEmbeddingProvider provider;
            if (opts.IsTei)
            {
                provider = new TeiEmbeddingProvider(
                    new HttpClient { Timeout = TimeSpan.FromSeconds(opts.Tei.TimeoutSeconds) },
                    sp.GetRequiredService<IOptions<EmbeddingOptions>>(),
                    sp.GetRequiredService<ILogger<TeiEmbeddingProvider>>());
            }
            else if (opts.Provider.Equals("openai", StringComparison.OrdinalIgnoreCase) && opts.OpenAiCompatible.Enabled)
            {
                provider = new OpenAiCompatibleEmbeddingProvider(new HttpClient(), opts.OpenAiCompatible, sp.GetRequiredService<ILogger<OpenAiCompatibleEmbeddingProvider>>());
            }
            else
            {
                provider = new HashingEmbeddingProvider();
            }

            if (provider.Dimension != EmbeddingOptions.RequiredDimension)
            {
                throw new InvalidOperationException($"Embedding provider dimension must be {EmbeddingOptions.RequiredDimension}.");
            }

            return provider;
        });

        services.AddSingleton<ISummaryGenerator, ExtractiveSummaryGenerator>();
        services.AddSingleton<ISummaryDraftValidator, SummaryDraftValidator>();
        services.AddScoped<ChunkEmbeddingService>();
        services.AddScoped<KnowledgeIndexer>();
        return services;
    }
}
