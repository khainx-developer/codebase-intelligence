using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Linking;

/// <summary>
/// One link to store. There is no Origin: the store always writes <see cref="Origin.SourceLink"/>.
/// A null <paramref name="TargetId"/> means the target is unresolved and <paramref name="TargetKey"/> is kept as the external key.
/// </summary>
public sealed record LinkRecord(
    RepositoryId Repository,
    EntityKind SourceKind,
    Guid SourceId,
    int? SourceVersion,
    RelationshipType Type,
    string TargetKey,
    EntityKind? TargetKind,
    Guid? TargetId,
    LinkEvidence Evidence);

/// <summary>The stored document and its section ranges, used to attribute a line of text to a section.</summary>
public sealed record LinkDocumentInfo(DocumentId Id, int Version, string ContentHash, IReadOnlyList<LinkSectionInfo> Sections);

public sealed record LinkSectionInfo(SectionId Id, int Level, int StartLine, int EndLine);

/// <summary>
/// A candidate link to store: an ingested issue and a current file that one document section named together.
/// Stored with <see cref="Origin.Candidate"/>; never a fact.
/// </summary>
public sealed record CandidateLinkRecord(
    RepositoryId Repository,
    string IssueKey,
    Guid FileId,
    string Path,
    LinkEvidence Evidence,
    Confidence Confidence);

/// <summary>A current source chunk's text, read from the ingestion output, for scanning source comments.</summary>
public sealed record SourceChunkText(string Path, string Language, string CommitSha, int StartLine, string Text);

/// <summary>A stored candidate link as read back for one issue.</summary>
public sealed record CandidateLinkRow(
    string Path,
    Guid FileId,
    Confidence Confidence,
    LinkReviewStatus Status,
    LinkEvidence Evidence);
