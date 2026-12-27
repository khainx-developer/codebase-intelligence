using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.EvaluationTests;

internal sealed record EvalQuestion(string Text, IReadOnlySet<string> Expected);

internal static class RecallMeasurement
{
    public const string TeiUrlVariable = "EVAL_TEI_URL";
    public const string TeiModelVariable = "EVAL_TEI_MODEL";
    public const string DefaultTeiModel = "BAAI/bge-small-en-v1.5";

    public static IReadOnlyDictionary<string, string?> TeiConfiguration(string baseUrl, string model) =>
        new Dictionary<string, string?>
        {
            ["Embedding:Provider"] = "tei",
            ["Embedding:Tei:BaseUrl"] = baseUrl,
            ["Embedding:Tei:Model"] = model,
        };

    public static string? TeiUrl() => Environment.GetEnvironmentVariable(TeiUrlVariable);

    public static string TeiModel() => Environment.GetEnvironmentVariable(TeiModelVariable) ?? DefaultTeiModel;

    /// <summary>Wraps the configured provider so a test can change the similarity floor between runs without re-indexing.</summary>
    public static void MakeThresholdTunable(IServiceCollection services, TunableThreshold threshold)
    {
        var original = services.Last(d => d.ServiceType == typeof(IEmbeddingProvider));
        services.Remove(original);
        services.AddSingleton<IEmbeddingProvider>(sp =>
            new TunableProvider((IEmbeddingProvider)original.ImplementationFactory!(sp), threshold));
    }

    public static async Task<double> RecallAt10Async(
        IKnowledgeContextService context,
        WorkspaceId workspace,
        IEnumerable<EvalQuestion> questions,
        CancellationToken ct)
    {
        var total = 0;
        var hits = 0;
        foreach (var q in questions)
        {
            total++;
            var result = await context.GetAsync(workspace, new KnowledgeContextRequest(q.Text, 4000, null, null, null, false), ct);
            var facts = result.Value!.Facts.Take(10);
            if (facts.Any(f => q.Expected.Any(e =>
                    f.Title.Contains(e, StringComparison.OrdinalIgnoreCase)
                    || f.Snippet.Contains(e, StringComparison.OrdinalIgnoreCase))))
            {
                hits++;
            }
        }

        return total == 0 ? 0 : hits / (double)total;
    }

    internal sealed class TunableThreshold
    {
        public double? Value { get; set; }
    }

    private sealed class TunableProvider(IEmbeddingProvider inner, TunableThreshold threshold) : IEmbeddingProvider
    {
        public string Model => inner.Model;
        public int Dimension => inner.Dimension;
        public double MinSimilarity => threshold.Value ?? inner.MinSimilarity;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) =>
            inner.EmbedAsync(texts, ct);

        public Task<float[]> EmbedQueryAsync(string question, CancellationToken ct) =>
            inner.EmbedQueryAsync(question, ct);
    }
}
