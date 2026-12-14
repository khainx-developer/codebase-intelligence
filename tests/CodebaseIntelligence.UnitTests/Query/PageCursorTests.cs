using CodebaseIntelligence.Application.Abstractions.Query;

namespace CodebaseIntelligence.UnitTests.Query;

public sealed class PageCursorTests
{
    [Fact]
    public void Encode_decode_roundtrip_preserves_rank_bits()
    {
        const string fingerprint = "fp";
        var rank = BitConverter.Int32BitsToSingle(0x40400000);
        var payload = new CursorPayload(Guid.NewGuid(), rank, null, null);
        var encoded = PageCursor.Encode(payload, fingerprint);
        Assert.True(PageCursor.TryDecode(encoded, fingerprint, out var decoded));
        Assert.Equal(payload.SymbolId, decoded.SymbolId);
        Assert.Equal(payload.Rank, decoded.Rank);
        Assert.Equal(BitConverter.SingleToInt32Bits(rank), BitConverter.SingleToInt32Bits(decoded.Rank!.Value));
    }

    [Fact]
    public void TryDecode_fails_for_wrong_fingerprint_or_garbage()
    {
        var encoded = PageCursor.Encode(new CursorPayload(Guid.NewGuid(), 1f, null, null), "a");
        Assert.False(PageCursor.TryDecode(encoded, "b", out _));
        Assert.False(PageCursor.TryDecode("not-valid", "a", out _));
    }
}
