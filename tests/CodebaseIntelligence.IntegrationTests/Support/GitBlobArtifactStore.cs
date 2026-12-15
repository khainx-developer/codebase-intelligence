using System.Diagnostics;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Infrastructure.Artifacts;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal sealed class GitBlobArtifactStore(LocalFileArtifactStore inner, string gitRepositoryPath) : IArtifactStore
{
    public Task<ArtifactRef> PutAsync(Stream content, CancellationToken cancellationToken) =>
        inner.PutAsync(content, cancellationToken);

    public Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken) =>
        sha256.Length == 40
            ? Task.FromResult(true)
            : inner.ExistsAsync(sha256, cancellationToken);

    public async Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken)
    {
        if (sha256.Length == 64 && sha256.All(Uri.IsHexDigit))
        {
            return await inner.OpenReadAsync(sha256, cancellationToken);
        }

        if (sha256.Length == 40 && sha256.All(c => Uri.IsHexDigit(c)))
        {
            var bytes = await ReadGitBlobAsync(gitRepositoryPath, sha256, cancellationToken);
            return bytes is null ? null : new MemoryStream(bytes);
        }

        return null;
    }

    private static async Task<byte[]?> ReadGitBlobAsync(string repositoryPath, string blobSha, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = $"cat-file blob {blobSha}",
            WorkingDirectory = repositoryPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(psi);
        if (process is null)
        {
            return null;
        }

        await using var stdout = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(stdout, ct);
        var wait = process.WaitForExitAsync(ct);
        await Task.WhenAll(copy, wait);
        return process.ExitCode == 0 ? stdout.ToArray() : null;
    }
}
