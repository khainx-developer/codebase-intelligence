using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.Worker;

public sealed class EmbeddingBackfillOptions
{
    public const string SectionName = "EmbeddingBackfill";

    public bool Enabled { get; set; } = true;

    public int PollIntervalSeconds { get; set; } = 60;
}

public static class EmbeddingBackfillServiceCollectionExtensions
{
    public static IServiceCollection AddEmbeddingBackfillOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmbeddingBackfillOptions>()
            .Bind(configuration.GetSection(EmbeddingBackfillOptions.SectionName))
            .Validate(o => o.PollIntervalSeconds > 0, "EmbeddingBackfill:PollIntervalSeconds must be greater than 0")
            .ValidateOnStart();
        return services;
    }
}
