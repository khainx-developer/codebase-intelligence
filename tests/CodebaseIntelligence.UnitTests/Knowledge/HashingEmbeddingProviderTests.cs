using CodebaseIntelligence.Knowledge.Embedding;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class HashingEmbeddingProviderTests
{
    [Fact]
    public void EmbedOne_is_deterministic_and_unit_length()
    {
        var provider = new HashingEmbeddingProvider(dimension: 64);
        var a = provider.EmbedOne("CustomerRepository saves data");
        var b = provider.EmbedOne("CustomerRepository saves data");

        Assert.Equal(a, b);
        var norm = Math.Sqrt(a.Sum(v => v * v));
        Assert.InRange(norm, 0.99, 1.01);
    }

    [Fact]
    public void Tokenize_splits_camel_case()
    {
        var tokens = HashingEmbeddingProvider.Tokenize("GetCustomerById").ToList();
        Assert.Contains("get", tokens);
        Assert.Contains("customer", tokens);
        Assert.Contains("by", tokens);
        Assert.Contains("id", tokens);
    }

    [Fact]
    public async Task EmbedAsync_returns_one_vector_per_text()
    {
        var provider = new HashingEmbeddingProvider(dimension: 32);
        var vectors = await provider.EmbedAsync(["alpha", "beta"], CancellationToken.None);
        Assert.Equal(2, vectors.Count);
        Assert.Equal(32, vectors[0].Length);
        Assert.NotEqual(vectors[0], vectors[1]);
    }
}
