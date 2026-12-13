using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Collects symbols, pending relationships and diagnostics for one run. Relationship targets stay as keys until
/// <see cref="Build"/>, when each key is resolved to a repository symbol or kept as an external key.
/// </summary>
internal sealed class ExtractionBuilder(RepositoryId repositoryId, string commitSha)
{
    private readonly Dictionary<string, ExtractedSymbol> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _parentKeys = new(StringComparer.Ordinal);
    private readonly List<PendingRelationship> _pending = [];
    private readonly List<AnalysisDiagnostic> _diagnostics = [];

    public SourceReference Reference(string path, int startLine, int endLine) =>
        new(repositoryId, commitSha, path, startLine, endLine);

    public bool ContainsSymbol(string key) => _symbols.ContainsKey(key);

    /// <summary>The first declaration wins: partial types and namespaces span several files with one key.</summary>
    public void AddSymbol(
        string key,
        string name,
        string qualifiedName,
        SymbolKind kind,
        string? parentKey,
        string? signature,
        string? accessibility,
        SourceReference evidence,
        string extractionMethod)
    {
        if (_symbols.ContainsKey(key))
        {
            return;
        }

        _parentKeys[key] = parentKey;
        _symbols.Add(key, new ExtractedSymbol(
            SymbolId.For(repositoryId, key),
            key,
            name,
            qualifiedName,
            kind,
            SourceLanguage.CSharp,
            null,
            signature,
            accessibility,
            evidence,
            extractionMethod,
            DotNetCodeAnalyzer.AnalyzerVersion));
    }

    public void AddRelationship(
        string sourceKey,
        RelationshipType type,
        string targetKey,
        Confidence confidence,
        SourceReference evidence,
        string extractionMethod) =>
        _pending.Add(new PendingRelationship(sourceKey, type, targetKey, confidence, evidence, extractionMethod));

    public void AddDiagnostic(AnalysisDiagnostic diagnostic) => _diagnostics.Add(diagnostic);

    public CodeExtractionResult Build()
    {
        var relationships = new Dictionary<RelationshipId, ExtractedRelationship>();
        foreach (var pending in _pending)
        {
            if (!_symbols.ContainsKey(pending.SourceKey))
            {
                _diagnostics.Add(new AnalysisDiagnostic(
                    AnalysisSeverity.Error,
                    "orphan-relationship",
                    $"Relationship {pending.Type} has no extracted source '{pending.SourceKey}'.",
                    pending.Evidence.Path,
                    pending.Evidence.StartLine));
                continue;
            }

            var sourceId = SymbolId.For(repositoryId, pending.SourceKey);
            var targetId = _symbols.ContainsKey(pending.TargetKey) ? SymbolId.For(repositoryId, pending.TargetKey) : (SymbolId?)null;
            var externalKey = targetId is null ? pending.TargetKey : null;
            var id = RelationshipId.For(
                EntityKind.Symbol,
                sourceId.Value,
                pending.Type,
                targetId is null ? null : EntityKind.Symbol,
                targetId?.Value,
                externalKey);

            relationships.TryAdd(id, new ExtractedRelationship(
                id,
                sourceId,
                pending.Type,
                targetId,
                externalKey,
                Origin.Deterministic,
                pending.Confidence,
                pending.Evidence,
                pending.ExtractionMethod,
                DotNetCodeAnalyzer.AnalyzerVersion));
        }

        var symbols = _symbols.Keys
            .OrderBy(key => key, StringComparer.Ordinal)
            .Select(key =>
            {
                var symbol = _symbols[key];
                SymbolId? parentId = _parentKeys[key] is { } parentKey && _symbols.ContainsKey(parentKey)
                    ? SymbolId.For(repositoryId, parentKey)
                    : null;
                return symbol with { ParentId = parentId };
            })
            .ToList();

        return new CodeExtractionResult(
            symbols,
            relationships.Values.OrderBy(r => r.Id.Value).ToList(),
            _diagnostics
                .OrderBy(d => d.Path ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(d => d.Line ?? 0)
                .ThenBy(d => d.Code, StringComparer.Ordinal)
                .ThenBy(d => d.Message, StringComparer.Ordinal)
                .ToList());
    }

    private sealed record PendingRelationship(
        string SourceKey,
        RelationshipType Type,
        string TargetKey,
        Confidence Confidence,
        SourceReference Evidence,
        string ExtractionMethod);
}
