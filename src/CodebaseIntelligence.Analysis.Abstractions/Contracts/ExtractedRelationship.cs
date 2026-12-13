using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>
/// A typed edge. The target is either a symbol extracted from the repository (<see cref="TargetSymbolId"/>) or an
/// external key such as a framework member or a package that is not itself extracted (<see cref="TargetExternalKey"/>).
/// Exactly one of the two is set.
/// </summary>
public sealed record ExtractedRelationship(
    RelationshipId Id,
    SymbolId SourceId,
    RelationshipType Type,
    SymbolId? TargetSymbolId,
    string? TargetExternalKey,
    Origin Origin,
    Confidence Confidence,
    SourceReference Evidence,
    string ExtractionMethod,
    string AnalyzerVersion);
