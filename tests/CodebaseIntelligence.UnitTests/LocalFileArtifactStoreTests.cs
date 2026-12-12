using System.Text;
using CodebaseIntelligence.Infrastructure.Artifacts;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests;

public sealed class LocalFileArtifactStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ci-artifacts-" + Guid.NewGuid().ToString("N"));
    private readonly LocalFileArtifactStore _store;

    public LocalFileArtifactStoreTests() =>
        _store = new LocalFileArtifactStore(Options.Create(new ArtifactStoreOptions { RootPath = _root }));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static MemoryStream Bytes(string s) => new(Encoding.UTF8.GetBytes(s));

    [Fact]
    public async Task Put_then_read_returns_same_content()
    {
        var ct = TestContext.Current.CancellationToken;
        var artifact = await _store.PutAsync(Bytes("hello"), ct);

        await using var stream = await _store.OpenReadAsync(artifact.Sha256, ct);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        Assert.Equal("hello", await reader.ReadToEndAsync(ct));
        Assert.Equal(5, artifact.SizeBytes);
    }

    [Fact]
    public async Task Put_is_idempotent_and_content_addressed()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = await _store.PutAsync(Bytes("same"), ct);
        var second = await _store.PutAsync(Bytes("same"), ct);

        Assert.Equal(first, second);
        Assert.Single(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Missing_artifact_returns_null_and_does_not_exist()
    {
        var ct = TestContext.Current.CancellationToken;
        var missing = new string('a', 64);
        Assert.Null(await _store.OpenReadAsync(missing, ct));
        Assert.False(await _store.ExistsAsync(missing, ct));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("short")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task Invalid_hash_is_rejected(string hash) =>
        await Assert.ThrowsAsync<ArgumentException>(() => _store.ExistsAsync(hash, TestContext.Current.CancellationToken));
}
