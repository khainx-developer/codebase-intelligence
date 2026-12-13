using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class Symbol
{
    public required SymbolId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    /// <summary>References <see cref="SourceFile.Id"/> for the file version span in force at extraction time.</summary>
    public required FileId FileId { get; init; }

    /// <summary>Stable key within the repository, e.g. a Roslyn documentation-comment ID. See ADR 0004.</summary>
    public required string Key { get; init; }
    public required string Name { get; set; }
    public required string QualifiedName { get; set; }
    public required SymbolKind Kind { get; set; }
    public SourceLanguage Language { get; set; }
    public SymbolId? ParentId { get; set; }
    public string? Signature { get; set; }
    public string? Accessibility { get; set; }

    public required SourceEvidence Evidence { get; set; }
    public required string ExtractionMethod { get; set; }
    public required string AnalyzerVersion { get; set; }

    public required int ValidFromVersion { get; set; }
    public int? ValidToVersion { get; set; }
}
