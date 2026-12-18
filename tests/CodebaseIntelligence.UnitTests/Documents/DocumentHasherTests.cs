using System.Text;
using CodebaseIntelligence.Connectors.Documents;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class DocumentHasherTests
{
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static string NormalizeAndHash(byte[] bytes)
    {
        Assert.True(DocumentHasher.TryNormalize(bytes, out var text));
        return DocumentHasher.Hash(text);
    }

    [Fact]
    public void Same_bytes_hash_the_same_and_one_changed_character_differs()
    {
        var original = Encoding.UTF8.GetBytes("# Title\n\nSome body text.\n");
        var changed = Encoding.UTF8.GetBytes("# Title\n\nSome body tex7.\n");

        Assert.Equal(NormalizeAndHash(original), NormalizeAndHash(original));
        Assert.NotEqual(NormalizeAndHash(original), NormalizeAndHash(changed));
        Assert.Equal(EmptySha256, NormalizeAndHash([]));
    }

    [Fact]
    public void Bom_and_crlf_are_normalized_before_hashing()
    {
        var plain = Encoding.UTF8.GetBytes("# Title\n\nBody line.\n");
        var bomCrlf = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(Encoding.UTF8.GetBytes("# Title\r\n\r\nBody line.\r\n"))
            .ToArray();
        var loneCr = Encoding.UTF8.GetBytes("# Title\r\rBody line.\r");

        Assert.True(DocumentHasher.TryNormalize(bomCrlf, out var normalized));
        Assert.Equal("# Title\n\nBody line.\n", normalized);
        Assert.True(DocumentHasher.TryNormalize(loneCr, out var fromLoneCr));
        Assert.Equal("# Title\n\nBody line.\n", fromLoneCr);

        Assert.Equal(NormalizeAndHash(plain), NormalizeAndHash(bomCrlf));
        Assert.Equal(NormalizeAndHash(plain), NormalizeAndHash(loneCr));
    }

    [Fact]
    public void Hash_is_lowercase_hex_sha256()
    {
        var hash = DocumentHasher.Hash("abc");

        Assert.Equal(AbcSha256, hash);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash.ToLowerInvariant(), hash);
        Assert.Equal(EmptySha256, DocumentHasher.Hash(""));
    }

    [Fact]
    public void Invalid_utf8_is_rejected()
    {
        byte[] invalid = [0xFF, 0xFE, 0x41];

        Assert.False(DocumentHasher.TryNormalize(invalid, out var text));
        Assert.Equal("", text);
    }
}
