using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Documents;

public sealed record DocumentRow(
    DocumentId Id,
    RepositoryId RepositoryId,
    string SourcePath,
    string ContentHash,
    int Version,
    Origin Origin);

public sealed record SectionRow(
    SectionId Id,
    DocumentId DocumentId,
    RepositoryId RepositoryId,
    string SourcePath,
    int Version,
    int Ordinal,
    int Level,
    string Title,
    string Text,
    int StartLine,
    int EndLine,
    Origin Origin);

public enum DocumentSourceType
{
    Document = 0,
    Section = 1,
}

/// <summary>Keyset position after a hit: score descending, then source type, then id.</summary>
public sealed record DocumentCursor(float Score, int SourceOrdinal, Guid Id);

/// <param name="Id">The document id for a document hit, the section id for a section hit.</param>
/// <param name="SectionId">Null for a document hit.</param>
/// <param name="MatchedField">title, body or path.</param>
public sealed record DocumentHitRow(
    DocumentSourceType SourceType,
    Guid Id,
    Guid DocumentId,
    Guid? SectionId,
    RepositoryId RepositoryId,
    int Version,
    string Title,
    string Path,
    string Snippet,
    int StartLine,
    int EndLine,
    float Score,
    string MatchedField);
