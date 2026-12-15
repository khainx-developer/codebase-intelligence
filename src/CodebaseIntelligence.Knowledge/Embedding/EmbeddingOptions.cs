using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public const int RequiredDimension = 384;

    [Required]
    public string Provider { get; init; } = "hashing";

    public OpenAiCompatibleOptions OpenAiCompatible { get; init; } = new();
}

internal sealed class OpenAiCompatibleOptions
{
    public bool Enabled { get; init; }

    [Url]
    public string? BaseUrl { get; init; }

    public string? ApiKey { get; init; }

    public string Model { get; init; } = "text-embedding-3-small";
}
