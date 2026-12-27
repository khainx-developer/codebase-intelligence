using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class TeiEmbeddingProvider(
    HttpClient http,
    IOptions<EmbeddingOptions> options,
    ILogger<TeiEmbeddingProvider> logger) : IEmbeddingProvider
{
    // bge models are trained with this instruction on the question side only.
    internal const string QueryInstruction = "Represent this sentence for searching relevant passages: ";

    private TeiEmbeddingOptions Tei => options.Value.Tei;

    public string Model => Tei.Model ?? throw new InvalidOperationException("Embedding:Tei:Model is not configured.");
    public int Dimension => EmbeddingOptions.RequiredDimension;
    public double MinSimilarity => Tei.MinVectorSimilarity;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct) =>
        PostAsync(texts, ct);

    public async Task<float[]> EmbedQueryAsync(string question, CancellationToken ct) =>
        (await PostAsync([QueryInstruction + question], ct))[0];

    private async Task<IReadOnlyList<float[]>> PostAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        var cap = Tei.MaxInputChars;
        var truncated = 0;
        var inputs = new string[texts.Count];
        for (var i = 0; i < texts.Count; i++)
        {
            if (texts[i].Length > cap)
            {
                inputs[i] = texts[i][..cap];
                truncated++;
            }
            else
            {
                inputs[i] = texts[i];
            }
        }

        if (truncated > 0)
        {
            logger.LogWarning("Truncated {TruncatedCount} of {InputCount} embedding inputs to {MaxInputChars} characters", truncated, inputs.Length, cap);
        }

        try
        {
            using var resp = await http.PostAsJsonAsync(
                new Uri(Tei.BaseUrl!.TrimEnd('/') + "/embed"),
                new EmbedRequest(inputs, true),
                ct);
            resp.EnsureSuccessStatusCode();
            var vectors = await resp.Content.ReadFromJsonAsync<float[][]>(ct);
            if (vectors is null || vectors.Length != inputs.Length || vectors.Any(v => v is null || v.Length != Dimension))
            {
                throw new EmbeddingUnavailableException("Embedding response shape or dimension was invalid.");
            }

            return vectors;
        }
        catch (EmbeddingUnavailableException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Embedding server request failed");
            throw new EmbeddingUnavailableException("Embedding server request failed.", ex);
        }
    }

    private sealed record EmbedRequest(
        [property: JsonPropertyName("inputs")] IReadOnlyList<string> Inputs,
        [property: JsonPropertyName("truncate")] bool Truncate);
}
