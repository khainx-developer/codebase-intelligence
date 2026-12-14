using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.TypeScript;

internal static class ExtractionMapper
{
    public static CodeExtractionResult Map(ExtractionDocumentDto document, CodeAnalysisRequest request)
    {
        if (document.SchemaVersion != 1)
        {
            throw new ExtractionValidationException($"Unsupported schemaVersion {document.SchemaVersion}.");
        }

        if (string.IsNullOrWhiteSpace(document.AnalyzerVersion))
        {
            throw new ExtractionValidationException("analyzerVersion is required.");
        }

        var symbolKeys = document.Symbols.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var symbolDtosByKey = new Dictionary<string, SymbolDto>(StringComparer.Ordinal);
        foreach (var symbol in document.Symbols)
        {
            ValidateSymbol(symbol);
            if (symbol.ParentKey is not null && !symbolKeys.Contains(symbol.ParentKey))
            {
                throw new ExtractionValidationException($"Symbol '{symbol.Key}' references missing parent '{symbol.ParentKey}'.");
            }

            if (symbol.ParentKey is null && symbol.Kind is not (SymbolKindDto.Module or SymbolKindDto.Project or SymbolKindDto.Package))
            {
                throw new ExtractionValidationException($"Symbol '{symbol.Key}' of kind {symbol.Kind} requires a parentKey.");
            }

            symbolDtosByKey.TryAdd(symbol.Key, symbol);
        }

        var symbolsByKey = symbolDtosByKey.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var symbol = pair.Value;
                return new ExtractedSymbol(
                    SymbolId.For(request.RepositoryId, symbol.Key),
                    symbol.Key,
                    symbol.Name,
                    symbol.QualifiedName,
                    MapKind(symbol.Kind),
                    MapLanguage(symbol.Language),
                    null,
                    symbol.Signature,
                    symbol.Accessibility,
                    MapEvidence(symbol.Evidence, request),
                    symbol.ExtractionMethod,
                    TypeScriptCodeAnalyzer.AnalyzerVersion);
            },
            StringComparer.Ordinal);

        var symbolsWithParents = symbolsByKey.Keys
            .OrderBy(key => key, StringComparer.Ordinal)
            .Select(key =>
            {
                var symbol = symbolsByKey[key];
                var dto = symbolDtosByKey[key];
                SymbolId? parentId = dto.ParentKey is null
                    ? null
                    : SymbolId.For(request.RepositoryId, dto.ParentKey);
                return symbol with { ParentId = parentId };
            })
            .ToList();

        var relationships = new Dictionary<RelationshipId, ExtractedRelationship>();
        foreach (var relationship in document.Relationships)
        {
            ValidateRelationship(relationship);
            if (!symbolsByKey.ContainsKey(relationship.SourceKey))
            {
                throw new ExtractionValidationException($"Relationship {relationship.Type} references unknown source '{relationship.SourceKey}'.");
            }

            if (relationship.Origin != OriginDto.Deterministic)
            {
                throw new ExtractionValidationException($"Unsupported origin '{relationship.Origin}'.");
            }

            var sourceId = SymbolId.For(request.RepositoryId, relationship.SourceKey);
            var resolveToSymbol = relationship.Type == RelationshipTypeDto.Imports
                ? relationship.TargetKey.StartsWith("module:", StringComparison.Ordinal)
                  && symbolsByKey.ContainsKey(relationship.TargetKey)
                : symbolsByKey.ContainsKey(relationship.TargetKey);

            var targetId = resolveToSymbol
                ? SymbolId.For(request.RepositoryId, relationship.TargetKey)
                : (SymbolId?)null;
            var externalKey = targetId is null ? relationship.TargetKey : null;
            if (targetId is null && string.IsNullOrWhiteSpace(externalKey))
            {
                throw new ExtractionValidationException("Relationship target must resolve to a symbol key or external key.");
            }

            var id = RelationshipId.For(
                EntityKind.Symbol,
                sourceId.Value,
                MapType(relationship.Type),
                targetId is null ? null : EntityKind.Symbol,
                targetId?.Value,
                externalKey);

            relationships.TryAdd(id, new ExtractedRelationship(
                id,
                sourceId,
                MapType(relationship.Type),
                targetId,
                externalKey,
                Origin.Deterministic,
                MapConfidence(relationship.Confidence),
                MapEvidence(relationship.Evidence, request),
                relationship.ExtractionMethod,
                TypeScriptCodeAnalyzer.AnalyzerVersion));
        }

        var diagnostics = document.Diagnostics
            .Select(MapDiagnostic)
            .OrderBy(d => d.Code, StringComparer.Ordinal)
            .ThenBy(d => d.Path, StringComparer.Ordinal)
            .ThenBy(d => d.Line)
            .ToList();

        return new CodeExtractionResult(
            symbolsWithParents,
            relationships.Values.OrderBy(r => r.Id.Value).ToList(),
            diagnostics);
    }

    private static void ValidateSymbol(SymbolDto symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol.Key))
        {
            throw new ExtractionValidationException("Symbol key is required.");
        }

        if (string.IsNullOrWhiteSpace(symbol.ExtractionMethod))
        {
            throw new ExtractionValidationException($"Symbol '{symbol.Key}' is missing extractionMethod.");
        }

        if (symbol.Accessibility is not null
            && !SymbolAccessibility.Values.Contains(symbol.Accessibility, StringComparer.Ordinal))
        {
            throw new ExtractionValidationException($"Symbol '{symbol.Key}' has invalid accessibility '{symbol.Accessibility}'.");
        }

        ValidateEvidence(symbol.Evidence, symbol.Key);
    }

    private static void ValidateRelationship(RelationshipDto relationship)
    {
        if (string.IsNullOrWhiteSpace(relationship.SourceKey) || string.IsNullOrWhiteSpace(relationship.TargetKey))
        {
            throw new ExtractionValidationException("Relationship sourceKey and targetKey are required.");
        }

        if (string.IsNullOrWhiteSpace(relationship.ExtractionMethod))
        {
            throw new ExtractionValidationException("Relationship extractionMethod is required.");
        }

        ValidateEvidence(relationship.Evidence, relationship.SourceKey);
    }

    private static void ValidateEvidence(EvidenceDto evidence, string context)
    {
        if (string.IsNullOrWhiteSpace(evidence.Path))
        {
            throw new ExtractionValidationException($"Evidence path is required for '{context}'.");
        }

        if (evidence.StartLine < 1 || evidence.EndLine < evidence.StartLine)
        {
            throw new ExtractionValidationException($"Evidence line range is invalid for '{context}'.");
        }
    }

    private static SourceReference MapEvidence(EvidenceDto evidence, CodeAnalysisRequest request) =>
        new(request.RepositoryId, request.CommitSha, evidence.Path, evidence.StartLine, evidence.EndLine);

    private static AnalysisDiagnostic MapDiagnostic(DiagnosticDto diagnostic) =>
        new(MapSeverity(diagnostic.Severity), diagnostic.Code, diagnostic.Message, diagnostic.Path, diagnostic.Line);

    private static SymbolKind MapKind(SymbolKindDto kind) => kind switch
    {
        SymbolKindDto.Module => SymbolKind.Module,
        SymbolKindDto.Function => SymbolKind.Function,
        SymbolKindDto.Class => SymbolKind.Class,
        SymbolKindDto.Constructor => SymbolKind.Constructor,
        SymbolKindDto.Method => SymbolKind.Method,
        SymbolKindDto.Property => SymbolKind.Property,
        SymbolKindDto.Project => SymbolKind.Project,
        SymbolKindDto.Package => SymbolKind.Package,
        _ => throw new ExtractionValidationException($"Unknown symbol kind '{kind}'."),
    };

    private static SourceLanguage MapLanguage(SourceLanguageDto language) => language switch
    {
        SourceLanguageDto.TypeScript => SourceLanguage.TypeScript,
        SourceLanguageDto.JavaScript => SourceLanguage.JavaScript,
        SourceLanguageDto.Unknown => SourceLanguage.Unknown,
        _ => throw new ExtractionValidationException($"Unknown language '{language}'."),
    };

    private static RelationshipType MapType(RelationshipTypeDto type) => type switch
    {
        RelationshipTypeDto.Contains => RelationshipType.Contains,
        RelationshipTypeDto.Imports => RelationshipType.Imports,
        RelationshipTypeDto.Calls => RelationshipType.Calls,
        RelationshipTypeDto.DependsOn => RelationshipType.DependsOn,
        _ => throw new ExtractionValidationException($"Unknown relationship type '{type}'."),
    };

    private static Confidence MapConfidence(ConfidenceDto confidence) => confidence switch
    {
        ConfidenceDto.High => Confidence.High,
        ConfidenceDto.Medium => Confidence.Medium,
        ConfidenceDto.Low => Confidence.Low,
        _ => throw new ExtractionValidationException($"Unknown confidence '{confidence}'."),
    };

    private static AnalysisSeverity MapSeverity(SeverityDto severity) => severity switch
    {
        SeverityDto.Info => AnalysisSeverity.Info,
        SeverityDto.Warning => AnalysisSeverity.Warning,
        SeverityDto.Error => AnalysisSeverity.Error,
        _ => throw new ExtractionValidationException($"Unknown severity '{severity}'."),
    };
}
