namespace CodebaseIntelligence.Connectors.GitHub;

public sealed class GitHubOptions
{
    public const string SectionName = "GitHub";

    public int MaxPages { get; init; } = 10;

    public int PageSize { get; init; } = 100;

    public int MaxPullRequestsPerRun { get; init; } = 500;

    public int MaxCommitsPerPullRequest { get; init; } = 250;

    public int MaxBodyLength { get; init; } = 8000;

    /// <summary>Re-fetched behind the cursor each run so updates that share a timestamp with it are not missed; upserts make it safe.</summary>
    public TimeSpan OverlapWindow { get; init; } = TimeSpan.FromMinutes(5);

    public static bool IsValid(GitHubOptions o) =>
        o.MaxPages > 0 && o.PageSize is > 0 and <= 100 && o.MaxPullRequestsPerRun > 0 && o.MaxCommitsPerPullRequest > 0
        && o.MaxBodyLength > 0 && o.OverlapWindow >= TimeSpan.Zero;
}
