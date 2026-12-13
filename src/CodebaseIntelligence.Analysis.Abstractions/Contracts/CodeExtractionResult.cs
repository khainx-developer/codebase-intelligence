namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>Output of one analysis run, sorted so that identical input yields identical output.</summary>
public sealed record CodeExtractionResult(
    IReadOnlyList<ExtractedSymbol> Symbols,
    IReadOnlyList<ExtractedRelationship> Relationships,
    IReadOnlyList<AnalysisDiagnostic> Diagnostics);
