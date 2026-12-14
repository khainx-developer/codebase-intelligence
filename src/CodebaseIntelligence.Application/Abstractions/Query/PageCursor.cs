using System.Text;
using System.Text.Json;

namespace CodebaseIntelligence.Application.Abstractions.Query;

public sealed record CursorPayload(Guid? SymbolId, float? Rank, Guid? RelationshipId, int? Depth);

public static class PageCursor
{
    public static string Encode(CursorPayload payload, string fingerprint) =>
        EncodeWithFingerprint(payload, fingerprint);

    public static bool TryDecode(string cursor, string fingerprint, out CursorPayload payload) =>
        TryDecodeWithFingerprint(cursor, fingerprint, out payload);

    public static string EncodeWithFingerprint(CursorPayload payload, string fingerprint)
    {
        var withFp = new Dictionary<string, object?>
        {
            ["fingerprint"] = fingerprint,
            ["symbolId"] = payload.SymbolId,
            ["rank"] = payload.Rank,
            ["relationshipId"] = payload.RelationshipId,
            ["depth"] = payload.Depth,
        };
        var json = JsonSerializer.Serialize(withFp);
        return Base64UrlEncode(Encoding.UTF8.GetBytes(json));
    }

    public static bool TryDecodeWithFingerprint(string cursor, string fingerprint, out CursorPayload payload)
    {
        payload = default!;
        try
        {
            var bytes = Base64UrlDecode(cursor);
            var json = Encoding.UTF8.GetString(bytes);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("fingerprint", out var fp)
                && fp.GetString() is { } stored
                && stored != fingerprint)
            {
                return false;
            }

            Guid? symbolId = root.TryGetProperty("symbolId", out var sid) && sid.ValueKind != JsonValueKind.Null
                ? sid.GetGuid()
                : null;
            float? rank = root.TryGetProperty("rank", out var rk) && rk.ValueKind == JsonValueKind.Number
                ? rk.GetSingle()
                : null;
            Guid? relId = root.TryGetProperty("relationshipId", out var rid) && rid.ValueKind != JsonValueKind.Null
                ? rid.GetGuid()
                : null;
            int? depth = root.TryGetProperty("depth", out var d) && d.ValueKind == JsonValueKind.Number
                ? d.GetInt32()
                : null;

            payload = new CursorPayload(symbolId, rank, relId, depth);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> data)
    {
        var s = Convert.ToBase64String(data);
        return s.TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] Base64UrlDecode(string s)
    {
        var padded = s.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2:
                padded += "==";
                break;
            case 3:
                padded += "=";
                break;
        }

        return Convert.FromBase64String(padded);
    }
}
