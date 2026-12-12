namespace CodebaseIntelligence.Application.Abstractions;

/// <summary>Content-addressed reference: the SHA-256 (lowercase hex) of the stored bytes.</summary>
public sealed record ArtifactRef(string Sha256, long SizeBytes);

/// <summary>Stores raw and derived content by hash, so writing the same content twice is a no-op.</summary>
public interface IArtifactStore
{
    Task<ArtifactRef> PutAsync(Stream content, CancellationToken cancellationToken);

    /// <summary>Returns null when the artifact does not exist.</summary>
    Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken);
}
