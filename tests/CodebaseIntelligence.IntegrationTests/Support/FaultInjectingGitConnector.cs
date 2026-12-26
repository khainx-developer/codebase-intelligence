using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.IntegrationTests.Support;

public sealed class FaultInjectingGitConnector(IGitConnector inner) : IGitConnector
{
    public int EnsureMirrorCallCount { get; private set; }

    public Exception? TransientException { get; set; }

    public Exception? PermanentExceptionOnResolve { get; set; }

    public Exception? TransientExceptionOnCheckout { get; set; }

    public Task<MirrorInfo> EnsureMirrorAsync(RepositoryId repository, string location, CancellationToken ct)
    {
        EnsureMirrorCallCount++;
        if (TransientException is not null)
        {
            throw TransientException;
        }

        return inner.EnsureMirrorAsync(repository, location, ct);
    }

    public Task<string> ResolveCommitAsync(RepositoryId repository, string refOrSha, CancellationToken ct)
    {
        if (PermanentExceptionOnResolve is not null)
        {
            throw PermanentExceptionOnResolve;
        }

        return inner.ResolveCommitAsync(repository, refOrSha, ct);
    }

    public Task<GitTreeListing> ListFilesAsync(RepositoryId repository, string commitSha, CancellationToken ct) =>
        inner.ListFilesAsync(repository, commitSha, ct);

    public Task<IGitCheckout> CheckoutAsync(RepositoryId repository, string commitSha, CancellationToken ct)
    {
        if (TransientExceptionOnCheckout is not null)
        {
            throw TransientExceptionOnCheckout;
        }

        return inner.CheckoutAsync(repository, commitSha, ct);
    }

    public Task<GitCommitRange> ListCommitsAsync(RepositoryId repository, string? fromShaExclusive, string toSha, int max, CancellationToken ct) =>
        inner.ListCommitsAsync(repository, fromShaExclusive, toSha, max, ct);

    public Task<bool> IsAncestorAsync(RepositoryId repository, string ancestorSha, string descendantSha, CancellationToken ct) =>
        inner.IsAncestorAsync(repository, ancestorSha, descendantSha, ct);
}
