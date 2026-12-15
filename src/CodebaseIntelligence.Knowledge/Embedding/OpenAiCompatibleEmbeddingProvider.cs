using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class OpenAiCompatibleEmbeddingProvider(
    HttpClient http,
    OpenAiCompatibleOptions options,
    ILogger<OpenAiCompatibleEmbeddingProvider> logger) : IEmbeddingProvider
{
    public string Model => options.Model;
    public int Dimension => EmbeddingOptions.RequiredDimension;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new EmbeddingUnavailableException("OpenAI-compatible embedding provider is disabled.");
        }

        if (string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            throw new EmbeddingUnavailableException("OpenAI-compatible BaseUrl is not configured.");
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(options.BaseUrl), "embeddings"));
            if (!string.IsNullOrEmpty(options.ApiKey))
            {
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + options.ApiKey);
            }

            req.Content = JsonContent.Create(new EmbedRequest(options.Model, texts));
            using var resp = await http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadFromJsonAsync<EmbedResponse>(ct);
            if (body?.Data is null || body.Data.Count != texts.Count)
            {
                throw new EmbeddingUnavailableException("Embedding response shape was invalid.");
            }

            return body.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToList();
        }
        catch (EmbeddingUnavailableException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Embedding provider request failed");
            throw new EmbeddingUnavailableException("Embedding provider request failed.", ex);
        }
    }

    private sealed record EmbedRequest(string Model, IReadOnlyList<string> Input);

    private sealed record EmbedResponse([property: JsonPropertyName("data")] IReadOnlyList<EmbedData> Data);

    private sealed record EmbedData(int Index, float[] Embedding);
}
