using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public const int RequiredDimension = 384;

    [Required]
    public string Provider { get; init; } = "hashing";

    public OpenAiCompatibleOptions OpenAiCompatible { get; init; } = new();

    public TeiEmbeddingOptions Tei { get; init; } = new();

    public bool IsTei => Provider.Equals("tei", StringComparison.OrdinalIgnoreCase);
}

internal sealed class OpenAiCompatibleOptions
{
    public bool Enabled { get; init; }

    public string? BaseUrl { get; init; }

    public string? ApiKey { get; init; }

    public string Model { get; init; } = "text-embedding-3-small";
}

internal sealed class TeiEmbeddingOptions
{
    public string? BaseUrl { get; init; }

    public string? Model { get; init; }

    // Must not exceed the server's --max-client-batch-size (64 in docker-compose.yml).
    public int BatchSize { get; init; } = 64;

    public int MaxInputChars { get; init; } = 2000;

    // Provisional until the evaluation sweep records the value in ADR 0033.
    public double MinVectorSimilarity { get; init; } = 0.5;

    public int TimeoutSeconds { get; init; } = 30;
}
