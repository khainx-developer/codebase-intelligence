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
