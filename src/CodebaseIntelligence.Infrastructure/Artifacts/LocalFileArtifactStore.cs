using System.Globalization;
using System.Security.Cryptography;
using CodebaseIntelligence.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Infrastructure.Artifacts;

internal sealed class LocalFileArtifactStore(IOptions<ArtifactStoreOptions> options) : IArtifactStore
{
    private readonly string _root = Path.GetFullPath(options.Value.RootPath);

    public async Task<ArtifactRef> PutAsync(Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_root);
        var tempPath = Path.Combine(_root, $".tmp-{Guid.NewGuid():N}");
        string hash;
        long size;

        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                size = 0;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await temp.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    size += read;
                }
            }

            hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            var target = PathFor(hash);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            // Same hash means same bytes, so an existing file is already correct (idempotent).
            if (!File.Exists(target))
            {
                File.Move(tempPath, target, overwrite: false);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        return new ArtifactRef(hash, size);
    }

    public Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken)
    {
        var path = PathFor(sha256);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(PathFor(sha256)));

    private string PathFor(string sha256)
    {
        // Reject anything that is not a 64-char hex digest so a caller can never escape the root.
        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Artifact hash must be a 64-character hex SHA-256.", nameof(sha256));
        }

        var lower = sha256.ToLower(CultureInfo.InvariantCulture);
        return Path.Combine(_root, lower[..2], lower[2..4], lower);
    }
}
