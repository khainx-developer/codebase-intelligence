using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using CodebaseIntelligence.Knowledge.Indexing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class ChunkingOptionsTests
{
    [Fact]
    public void Tei_provider_caps_chunks_at_1500_chars()
    {
        Assert.Equal(1500, new ChunkingOptions().EffectiveMaxChunkChars(teiProvider: true));
    }

    [Fact]
    public void Hashing_provider_keeps_8000_chars()
    {
        Assert.Equal(8000, new ChunkingOptions().EffectiveMaxChunkChars(teiProvider: false));
    }

    [Fact]
    public void Tei_provider_keeps_a_smaller_configured_value()
    {
        Assert.Equal(600, new ChunkingOptions { MaxChunkChars = 600 }.EffectiveMaxChunkChars(teiProvider: true));
    }

    [Fact]
    public void Provider_is_hashing_when_nothing_is_configured()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnowledge(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var embedding = provider.GetRequiredService<IEmbeddingProvider>();

        Assert.IsType<HashingEmbeddingProvider>(embedding);
    }

    [Fact]
    public void Provider_is_tei_when_configured()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Embedding:Provider"] = "tei",
            ["Embedding:Tei:BaseUrl"] = "http://localhost:8080",
            ["Embedding:Tei:Model"] = "BAAI/bge-small-en-v1.5",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnowledge(config);
        using var provider = services.BuildServiceProvider();

        var embedding = provider.GetRequiredService<IEmbeddingProvider>();

        Assert.IsType<TeiEmbeddingProvider>(embedding);
        Assert.Equal("BAAI/bge-small-en-v1.5", embedding.Model);
    }
}
