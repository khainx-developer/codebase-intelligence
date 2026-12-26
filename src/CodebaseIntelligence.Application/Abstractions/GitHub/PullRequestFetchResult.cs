namespace CodebaseIntelligence.Application.Abstractions.GitHub;

/// <summary>One fetch of pull requests, oldest update first.</summary>
/// <param name="PullRequests">Ascending by UpdatedAt, then Number.</param>
/// <param name="Capped">A cap (page or pull request) ended the fetch while GitHub still had more; never inferred from a short page.</param>
/// <param name="NextCursor">Greatest UpdatedAt among <paramref name="PullRequests"/>; null when nothing was fetched.</param>
public sealed record PullRequestFetchResult(
    IReadOnlyList<PullRequestSnapshot> PullRequests,
    bool Capped,
    DateTimeOffset? NextCursor);
