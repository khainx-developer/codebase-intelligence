using CodebaseIntelligence.Application.Abstractions.Retrieval;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public interface IEmbeddingProvider
{
    string Model { get; }
    int Dimension { get; }

    /// <summary>Minimum cosine similarity for a vector hit; tuned per model because score distributions differ.</summary>
    double MinSimilarity => RetrievalLimits.MinVectorSimilarity;

    /// <summary>Embeds indexed text (chunks). Never adds a query instruction.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct);

    /// <summary>Embeds a search question. Providers whose model expects a query instruction add it here.</summary>
    async Task<float[]> EmbedQueryAsync(string question, CancellationToken ct) =>
        (await EmbedAsync([question], ct))[0];
}
