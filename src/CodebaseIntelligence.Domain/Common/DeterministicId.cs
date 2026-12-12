using System.Security.Cryptography;
using System.Text;

namespace CodebaseIntelligence.Domain.Common;

/// <summary>
/// Derives stable GUIDs from natural keys so re-running ingestion upserts the same row instead of duplicating it.
/// </summary>
public static class DeterministicId
{
    private const char Separator = '\u001F';

    public static Guid From(string kind, params ReadOnlySpan<string> parts)
    {
        var joined = kind + Separator + string.Join(Separator, parts.ToArray());
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(joined), hash);
        return new Guid(hash[..16]);
    }

    /// <summary>Repository-relative paths use forward slashes regardless of host OS.</summary>
    public static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('/');
}
