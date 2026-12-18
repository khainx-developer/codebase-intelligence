using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Linking;

/// <summary>Limits on what one linker call accepts, so a caller cannot make a run unbounded.</summary>
public static class LinkLimits
{
    public const int MaxItemsPerCall = 10_000;

    /// <summary>Characters of one message, pull request or document that are scanned; the rest is skipped with a warning.</summary>
    public const int MaxTextChars = 1_000_000;

    public const int MaxWarnings = 20;
}

/// <summary>Git facts supplied by the caller. Nothing here is read from git or fetched from GitHub.</summary>
public sealed record GitLinkInput(
    WorkspaceId Workspace,
    RepositoryId Repository,
    IReadOnlyList<CommitInput> Commits,
    IReadOnlyList<string> BranchNames,
    IReadOnlyList<PullRequestInput> PullRequests);

public sealed record CommitInput(string Sha, string Message);

public sealed record PullRequestInput(int Number, string Title, string? Body);

/// <param name="SourcePath">Path of the document as stored.</param>
/// <param name="NormalizedText">The exact text that was hashed and split into sections (LF line endings).</param>
/// <param name="ContentHash">Hash of <paramref name="NormalizedText"/>; must equal the stored document's hash.</param>
public sealed record DocumentLinkInput(string SourcePath, string NormalizedText, string ContentHash);
