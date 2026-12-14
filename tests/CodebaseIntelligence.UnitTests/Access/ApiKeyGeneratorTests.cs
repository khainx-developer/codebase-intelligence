using System.Security.Cryptography;
using System.Text;
using CodebaseIntelligence.Application.Abstractions.Access;

namespace CodebaseIntelligence.UnitTests.Access;

public sealed class ApiKeyGeneratorTests
{
    [Fact]
    public void Generate_matches_format_and_hash_length()
    {
        var g = ApiKeyGenerator.Generate(RandomNumberGenerator.Create());
        Assert.Matches(@"^ci_[a-z0-9]{8}_[A-Za-z0-9_-]{43}$", g.FullKey);
        Assert.Equal(55, g.FullKey.Length);
        Assert.Equal(32, g.Hash.Length);
        Assert.NotEqual(g.Hash, Encoding.UTF8.GetBytes(g.FullKey));
    }

    [Fact]
    public void Generate_produces_distinct_keys()
    {
        var rng = RandomNumberGenerator.Create();
        var keys = Enumerable.Range(0, 100).Select(_ => ApiKeyGenerator.Generate(rng).FullKey).ToHashSet();
        Assert.Equal(100, keys.Count);
    }

    [Fact]
    public void Verify_detects_single_character_change()
    {
        var g = ApiKeyGenerator.Generate(RandomNumberGenerator.Create());
        Assert.True(ApiKeyGenerator.Verify(g.FullKey, g.Hash));
        var mutated = g.FullKey[..^1] + (g.FullKey[^1] == 'a' ? 'b' : 'a');
        Assert.False(ApiKeyGenerator.Verify(mutated, g.Hash));
    }

    [Theory]
    [InlineData("")]
    [InlineData("nope")]
    [InlineData("ci_short")]
    public void TryParse_rejects_invalid_shapes(string key)
    {
        Assert.False(ApiKeyGenerator.TryParse(key, out _));
    }
}
