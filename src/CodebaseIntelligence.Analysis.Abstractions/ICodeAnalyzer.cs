namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>Language analyzers implement this contract. Output is deterministic and carries evidence on every item.</summary>
public interface ICodeAnalyzer
{
    Task<CodeExtractionResult> AnalyzeAsync(CodeAnalysisRequest request, CancellationToken cancellationToken);
}
