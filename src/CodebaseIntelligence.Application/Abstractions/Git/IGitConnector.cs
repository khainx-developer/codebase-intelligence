using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Git;

public sealed record GitTreeEntry(string Path, string BlobSha, long SizeBytes, string? ArtifactSha256 = null);

public sealed record GitExcludedEntry(string Path, string Reason);

public sealed record GitTreeListing(
    IReadOnlyList<GitTreeEntry> Included,
    IReadOnlyList<GitExcludedEntry> Excluded);

public sealed record MirrorInfo(string Path, bool Created);

public interface IGitConnector
{
    Task<MirrorInfo> EnsureMirrorAsync(RepositoryId repository, string location, CancellationToken ct);

    Task<string> ResolveCommitAsync(RepositoryId repository, string refOrSha, CancellationToken ct);

    Task<GitTreeListing> ListFilesAsync(RepositoryId repository, string commitSha, CancellationToken ct);

    Task<IGitCheckout> CheckoutAsync(RepositoryId repository, string commitSha, CancellationToken ct);
}

public interface IGitCheckout : IAsyncDisposable
{
    string RootPath { get; }
}
