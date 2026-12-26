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

    /// <summary>Commits in <c>(fromShaExclusive, toSha]</c>, oldest first, at most <paramref name="max"/>; a null start lists everything reachable from <paramref name="toSha"/>.</summary>
    Task<GitCommitRange> ListCommitsAsync(RepositoryId repository, string? fromShaExclusive, string toSha, int max, CancellationToken ct);

    Task<bool> IsAncestorAsync(RepositoryId repository, string ancestorSha, string descendantSha, CancellationToken ct);
}

public interface IGitCheckout : IAsyncDisposable
{
    string RootPath { get; }
}
