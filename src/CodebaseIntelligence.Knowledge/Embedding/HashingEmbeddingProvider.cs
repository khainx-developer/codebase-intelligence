using System.Globalization;
using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed partial class HashingEmbeddingProvider : IEmbeddingProvider
{
    public const string ModelName = "hashing-v1";
    private readonly int _dimension;

    public HashingEmbeddingProvider(int dimension = EmbeddingOptions.RequiredDimension)
    {
        _dimension = dimension;
    }

    public string Model => ModelName;
    public int Dimension => _dimension;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        var vectors = new float[texts.Count][];
        for (var i = 0; i < texts.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            vectors[i] = EmbedOne(texts[i]);
        }

        return Task.FromResult<IReadOnlyList<float[]>>(vectors);
    }

    internal float[] EmbedOne(string text)
    {
        var vec = new float[_dimension];
        foreach (var token in Tokenize(text))
        {
            AddToken(vec, token, 1f);
        }

        for (var i = 0; i < text.Length - 2; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            var tri = text.AsSpan(i, Math.Min(3, text.Length - i)).ToString().ToLowerInvariant();
            AddToken(vec, "tri:" + tri, 0.3f);
        }

        Normalize(vec);
        return vec;
    }

    private static void AddToken(float[] vec, string token, float weight)
    {
        var hash = HashToIndex(token, vec.Length);
        vec[hash] += weight;
        vec[(hash * 31 + 7) % vec.Length] += weight * 0.5f;
    }

    private static int HashToIndex(string token, int dim)
    {
        unchecked
        {
            var h = 2166136261;
            foreach (var c in token)
            {
                h = (h ^ c) * 16777619;
            }

            return (int)((uint)h % (uint)dim);
        }
    }

    private static void Normalize(float[] vec)
    {
        double sum = 0;
        for (var i = 0; i < vec.Length; i++)
        {
            sum += vec[i] * vec[i];
        }

        if (sum <= 0)
        {
            return;
        }

        var scale = 1.0 / Math.Sqrt(sum);
        for (var i = 0; i < vec.Length; i++)
        {
            vec[i] = (float)(vec[i] * scale);
        }
    }

    internal static IEnumerable<string> Tokenize(string text)
    {
        var punct = Regex.Replace(text, @"[^A-Za-z0-9]+", " ");
        var camel = CamelBoundary().Replace(punct, "$1 $2");
        var lower = camel.ToLower(CultureInfo.InvariantCulture);
        return lower.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    [GeneratedRegex(@"([a-z0-9])([A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex CamelBoundary();
}
