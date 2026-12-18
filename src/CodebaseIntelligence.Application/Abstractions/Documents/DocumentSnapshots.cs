namespace CodebaseIntelligence.Application.Abstractions.Documents;

/// <summary>Normalised Markdown document handed from the connector to storage. No file-system types cross this boundary.</summary>
public sealed record DocumentSnapshot(string SourcePath, string ContentHash, IReadOnlyList<SectionSnapshot> Sections);

public sealed record SectionSnapshot(
    int Ordinal,
    int? ParentOrdinal,
    int Level,
    string Title,
    string Text,
    int StartLine,
    int EndLine);
