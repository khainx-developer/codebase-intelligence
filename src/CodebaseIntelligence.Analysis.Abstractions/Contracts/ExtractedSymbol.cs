using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>
/// A deterministic code entity. <see cref="Key"/> is the natural key within the repository (for C#, the
/// documentation comment ID; see ADR 0004), and <see cref="Id"/> is derived from it.
/// </summary>
public sealed record ExtractedSymbol(
    SymbolId Id,
    string Key,
    string Name,
    string QualifiedName,
    SymbolKind Kind,
    SourceLanguage Language,
    SymbolId? ParentId,
    string? Signature,
    string? Accessibility,
    SourceReference Evidence,
    string ExtractionMethod,
    string AnalyzerVersion);
