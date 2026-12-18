using System.Globalization;

namespace CodebaseIntelligence.Domain.Common;

/// <summary>
/// Provenance of an explicit link. <see cref="SourceEvidence"/> is commit-scoped and cannot describe a document
/// version, a branch or a pull request, so links carry this record next to it.
/// </summary>
/// <param name="Repository">Repository the source belongs to.</param>
/// <param name="SourceKind">Commit, Branch, PullRequest, Document or Section.</param>
/// <param name="Reference">Commit sha, branch name, pull request reference or document source path.</param>
/// <param name="DocumentVersion">Document version for Document and Section sources.</param>
/// <param name="CommitSha">Commit sha when the source is a commit.</param>
/// <param name="StartLine">1-based line within the source text (message, title and body, or document).</param>
/// <param name="EndLine">1-based, inclusive.</param>
/// <param name="JiraKey">The Jira key the link states, when the target is an issue.</param>
public sealed record LinkEvidence(
    string Repository,
    EntityKind SourceKind,
    string Reference,
    int? DocumentVersion,
    string? CommitSha,
    int StartLine,
    int EndLine,
    string? JiraKey)
{
    // Same 64-character column as SourceEvidence.CommitSha, which carries the marker.
    public const int MarkerMaxLength = 64;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Repository))
        {
            throw new ArgumentException("Link evidence requires a repository.", nameof(Repository));
        }

        if (string.IsNullOrWhiteSpace(Reference))
        {
            throw new ArgumentException("Link evidence requires a reference.", nameof(Reference));
        }

        if (StartLine < 1 || EndLine < StartLine)
        {
            throw new ArgumentException("Link evidence requires a 1-based line range with End >= Start.", nameof(StartLine));
        }
    }

    /// <summary>
    /// Short value for <c>SourceEvidence.CommitSha</c>: <c>link:&lt;kind&gt;:&lt;sha or @vN&gt;</c>. Sources with neither
    /// a sha nor a version (branches, pull requests) use their reference. Cut to 64 characters; never throws.
    /// </summary>
    public string ToMarker()
    {
        var tail = !string.IsNullOrEmpty(CommitSha)
            ? CommitSha
            : DocumentVersion is { } version
                ? string.Create(CultureInfo.InvariantCulture, $"@v{version}")
                : Reference;
        var marker = $"link:{SourceKind.ToString().ToLowerInvariant()}:{tail}";
        return marker.Length <= MarkerMaxLength ? marker : marker[..MarkerMaxLength];
    }
}
