using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;

namespace CodebaseIntelligence.IntegrationTests.Support;

/// <summary>Hashing vectors under a configurable model name, with a switchable outage and a failure on the Nth call.</summary>
internal sealed class FlakyEmbeddingProvider(string model = "flaky-test") : IEmbeddingProvider
{
    private readonly HashingEmbeddingProvider _inner = new();

    public bool Down { get; set; }
    public int? FailOnCall { get; set; }
    public int Calls { get; private set; }

    public string Model => model;
    public int Dimension => _inner.Dimension;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        Calls++;
        if (Down || Calls == FailOnCall)
        {
            throw new EmbeddingUnavailableException("simulated outage");
        }

        return _inner.EmbedAsync(texts, ct);
    }
}
