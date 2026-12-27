using CodebaseIntelligence.Knowledge.Embedding;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class EmbeddingOptionsValidatorTests
{
    private static readonly EmbeddingOptionsValidator Validator = new();

    private static EmbeddingOptions Tei(
        string provider = "tei",
        string? baseUrl = "http://localhost:8080",
        string? model = "BAAI/bge-small-en-v1.5",
        int batchSize = 64,
        double minSimilarity = 0.5) =>
        new()
        {
            Provider = provider,
            Tei = new TeiEmbeddingOptions { BaseUrl = baseUrl, Model = model, BatchSize = batchSize, MinVectorSimilarity = minSimilarity },
        };

    [Fact]
    public void Valid_tei_options_succeed()
    {
        Assert.True(Validator.Validate(null, Tei()).Succeeded);
    }

    [Fact]
    public void Hashing_with_no_tei_values_succeeds()
    {
        Assert.True(Validator.Validate(null, new EmbeddingOptions()).Succeeded);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://host/x")]
    public void Malformed_tei_base_url_fails_even_for_hashing(string url)
    {
        var result = Validator.Validate(null, Tei(provider: "hashing", baseUrl: url));

        Assert.True(result.Failed);
        Assert.Contains("Embedding:Tei:BaseUrl", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Tei_provider_requires_a_model(string? model)
    {
        var result = Validator.Validate(null, Tei(model: model));

        Assert.True(result.Failed);
        Assert.Contains("Embedding:Tei:Model", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Tei_provider_requires_a_base_url()
    {
        var result = Validator.Validate(null, Tei(baseUrl: null));

        Assert.True(result.Failed);
        Assert.Contains("Embedding:Tei:BaseUrl", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_batch_size_fails_and_names_the_setting(int batchSize)
    {
        var result = Validator.Validate(null, Tei(batchSize: batchSize));

        Assert.True(result.Failed);
        Assert.Contains("Embedding:Tei:BatchSize must be greater than 0", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Min_similarity_outside_unit_range_fails(double value)
    {
        var result = Validator.Validate(null, Tei(minSimilarity: value));

        Assert.True(result.Failed);
        Assert.Contains("Embedding:Tei:MinVectorSimilarity", result.FailureMessage, StringComparison.Ordinal);
    }
}
