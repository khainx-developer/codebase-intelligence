using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Requirements;

/// <summary>Where a returned item came from. Set the fields that apply; the rest stay null.</summary>
public sealed record EvidenceRef(
    string? JiraKey,
    Guid? DocumentId,
    int? DocumentVersion,
    Guid? SectionId,
    Guid? RepositoryId,
    string? CommitSha,
    string? Path,
    int? StartLine,
    int? EndLine);

public sealed record RequirementFilter(string? ProjectKey, string? Status);

public sealed record RequirementHit(
    string SourceType,
    string IssueKey,
    string Title,
    string Snippet,
    string MatchedField,
    Origin Origin,
    EvidenceRef Evidence);

public sealed record IssueView(
    string Key,
    string ProjectKey,
    string IssueType,
    string Status,
    string Summary,
    string Description,
    bool DescriptionTruncated,
    string SourceUrl,
    DateTimeOffset FetchedVersion,
    Origin Origin,
    EvidenceRef Evidence);

public sealed record CriterionView(int Ordinal, string Text, bool TextTruncated, Origin Origin, EvidenceRef Evidence);

public sealed record CommentView(
    string Id,
    string Author,
    DateTimeOffset CreatedAt,
    string Body,
    bool BodyTruncated,
    Origin Origin,
    EvidenceRef Evidence);

public enum ContextLinkKind
{
    Issue,
    DocumentSection,
    Document,
    Code,
    Unresolved,
}

/// <param name="Relation">The stored edge type. An edge that points at the issue from another issue is prefixed <c>Inverse</c>.</param>
/// <param name="Resolved">False when the other end is missing, replaced or inactive; the link is still returned with its evidence.</param>
public sealed record ContextLink(
    ContextLinkKind Kind,
    string Relation,
    Origin Origin,
    EvidenceRef Evidence,
    string? Title,
    string? TargetId,
    string? ExternalKey,
    string? Path,
    bool Resolved);

public sealed record IssueContext(
    IssueView Issue,
    IReadOnlyList<CriterionView> AcceptanceCriteria,
    IReadOnlyList<ContextLink> Links,
    IReadOnlyList<CommentView>? Comments,
    IReadOnlyList<string> Warnings,
    bool Truncated);

/// <param name="Relation">LinksTo, ParentOf, EpicOf (or the Inverse forms), SharedEpic or SourceLink.</param>
public sealed record RelatedIssue(string Key, string Summary, string Relation, Origin Origin, EvidenceRef Evidence);
