namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public interface IEmbeddingProvider
{
    string Model { get; }
    int Dimension { get; }

    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct);
}
