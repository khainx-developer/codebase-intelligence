using System.Security.Cryptography;
using System.Text;

namespace CodebaseIntelligence.Application.Abstractions.Access;

public static class ApiKeyGenerator
{
    public const string PrefixMarker = "ci_";
    private const int SecretBytes = 32;
    private const int PrefixLength = 8;
    private const string PrefixAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    public sealed record GeneratedKey(string FullKey, string Prefix, byte[] Hash);

    public static GeneratedKey Generate(RandomNumberGenerator rng)
    {
        var prefix = RandomPrefix(rng);
        var secretBytes = new byte[SecretBytes];
        rng.GetBytes(secretBytes);
        var secretPart = Base64UrlEncode(secretBytes);
        var fullKey = $"{PrefixMarker}{prefix}_{secretPart}";
        return new GeneratedKey(fullKey, prefix, Hash(fullKey));
    }

    public static bool TryParse(string presented, out string prefix)
    {
        prefix = string.Empty;
        if (string.IsNullOrEmpty(presented)
            || !presented.StartsWith(PrefixMarker, StringComparison.Ordinal)
            || presented.Length != 55)
        {
            return false;
        }

        var rest = presented.AsSpan(PrefixMarker.Length);
        var underscore = rest.IndexOf('_');
        if (underscore != PrefixLength)
        {
            return false;
        }

        var prefixSpan = rest[..PrefixLength];
        foreach (var c in prefixSpan)
        {
            if (!PrefixAlphabet.AsSpan().Contains(c))
            {
                return false;
            }
        }

        var secret = rest[(PrefixLength + 1)..];
        if (secret.Length != 43)
        {
            return false;
        }

        foreach (var c in secret)
        {
            if (!IsBase64UrlChar(c))
            {
                return false;
            }
        }

        prefix = prefixSpan.ToString();
        return true;
    }

    public static byte[] Hash(string fullKey) => SHA256.HashData(Encoding.UTF8.GetBytes(fullKey));

    public static bool Verify(string presented, byte[] storedHash)
    {
        var computed = Hash(presented);
        return CryptographicOperations.FixedTimeEquals(computed, storedHash);
    }

    private static string RandomPrefix(RandomNumberGenerator rng)
    {
        Span<byte> bytes = stackalloc byte[PrefixLength];
        rng.GetBytes(bytes);
        var chars = new char[PrefixLength];
        for (var i = 0; i < PrefixLength; i++)
        {
            chars[i] = PrefixAlphabet[bytes[i] % PrefixAlphabet.Length];
        }

        return new string(chars);
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> data)
    {
        var s = Convert.ToBase64String(data);
        return s.TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static bool IsBase64UrlChar(char c) =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_';
}
