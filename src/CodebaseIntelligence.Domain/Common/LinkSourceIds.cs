using System.Globalization;

namespace CodebaseIntelligence.Domain.Common;

/// <summary>Deterministic source ids for link sources that have no entity row: commits, branches and pull requests.</summary>
public static class LinkSourceIds
{
    private const string HeadsPrefix = "refs/heads/";

    public static Guid ForCommit(string repository, string sha) =>
        DeterministicId.From("link-commit", repository, sha);

    public static Guid ForBranch(string repository, string name) =>
        DeterministicId.From("link-branch", repository, name.StartsWith(HeadsPrefix, StringComparison.Ordinal) ? name[HeadsPrefix.Length..] : name);

    public static Guid ForPullRequest(string repository, int number) =>
        DeterministicId.From("link-pr", repository, number.ToString(CultureInfo.InvariantCulture));
}
