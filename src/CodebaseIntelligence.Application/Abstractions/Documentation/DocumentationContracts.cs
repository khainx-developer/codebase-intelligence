using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documentation;

public sealed record DocumentationHit(
    string SourceType,
    Guid DocumentId,
    Guid? SectionId,
    string Title,
    string Path,
    string Snippet,
    Origin Origin,
    EvidenceRef Evidence);

public sealed record DocumentSectionView(
    Guid DocumentId,
    Guid SectionId,
    string Title,
    string Text,
    bool TextTruncated,
    Origin Origin,
    EvidenceRef Evidence,
    IReadOnlyList<string> Warnings);
