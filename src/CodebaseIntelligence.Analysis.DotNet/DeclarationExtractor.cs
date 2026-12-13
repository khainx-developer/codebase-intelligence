using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using DomainSymbolKind = CodebaseIntelligence.Domain.Common.SymbolKind;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Two passes over every project. The first declares symbols, so each key exists before anything points at it. The
/// second emits relationships, so a Contains or Calls edge only targets a symbol the repository declares; anything
/// else is kept as an external key rather than dropped.
/// </summary>
internal sealed class DeclarationExtractor(ExtractionBuilder builder, string rootPath)
{
    internal const string ExtractionMethod = "roslyn-semantic";
    private const int MaxSummaryLength = 80;
    private const int HeaderLinesToCheck = 5;

    private static readonly SymbolDisplayFormat QualifiedNameFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeContainingType);

    /// <summary>Attribute types of common test frameworks. A method carrying one of these is a test, not a plain method.</summary>
    private static readonly HashSet<string> TestAttributeTypes = new(StringComparer.Ordinal)
    {
        "Xunit.FactAttribute",
        "Xunit.TheoryAttribute",
        "NUnit.Framework.TestAttribute",
        "NUnit.Framework.TestCaseAttribute",
        "Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute",
    };

    private readonly List<Declaration> _declarations = [];
    private readonly HashSet<(string Path, int Line, string Code)> _diagnosticKeys = new();

    private static readonly HashSet<string> MappedCompilerCodes = new(StringComparer.Ordinal)
    {
        "CS0246",
        "CS0103",
        "CS0117",
        "CS0234",
        "CS1061",
    };

    public async Task CollectAsync(Microsoft.CodeAnalysis.Project project, string projectRelativePath, CancellationToken cancellationToken)
    {
        var projectKey = ExtractionKeys.Project(projectRelativePath);
        var compilation = await project.GetCompilationAsync(cancellationToken);
        if (compilation is null)
        {
            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Warning,
                "project-no-compilation",
                "The project produced no compilation, so its sources were skipped.",
                projectRelativePath,
                null));
            return;
        }

        var errorCount = compilation.GetDiagnostics(cancellationToken).Count(d => d.Severity == DiagnosticSeverity.Error);
        if (errorCount > 0)
        {
            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Warning,
                "project-compile-errors",
                $"The project has {errorCount} compile errors; references it could not bind are reported separately.",
                projectRelativePath,
                null));
        }

        foreach (var document in project.Documents.Where(d => d.FilePath is not null).OrderBy(d => d.FilePath, StringComparer.Ordinal))
        {
            var relativePath = RepositoryPaths.Relative(rootPath, document.FilePath!);
            if (!RepositoryPaths.IsInside(relativePath) || RepositoryPaths.IsExcluded(relativePath))
            {
                continue;
            }

            var tree = await document.GetSyntaxTreeAsync(cancellationToken);
            if (tree is null || IsGenerated(tree))
            {
                continue;
            }

            CollectTree(tree, compilation.GetSemanticModel(tree), relativePath, projectKey);
        }

        foreach (var diagnostic in compilation.GetDiagnostics(cancellationToken))
        {
            if (diagnostic.Severity != DiagnosticSeverity.Error
                || !MappedCompilerCodes.Contains(diagnostic.Id)
                || diagnostic.Location.SourceTree is not { } sourceTree)
            {
                continue;
            }

            if (IsGenerated(sourceTree))
            {
                continue;
            }

            var path = RepositoryPaths.Relative(rootPath, sourceTree.FilePath);
            if (!RepositoryPaths.IsInside(path) || RepositoryPaths.IsExcluded(path))
            {
                continue;
            }

            var line = diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1;
            var code = "compiler-" + diagnostic.Id;
            if (!_diagnosticKeys.Add((path, line, code)))
            {
                continue;
            }

            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Warning,
                code,
                diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture),
                path,
                line));
        }
    }

    public void EmitRelationships(CancellationToken cancellationToken)
    {
        foreach (var declaration in _declarations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var evidence = Evidence(declaration.Syntax, declaration.RelativePath);

            if (declaration.ParentKey is { } parentKey && builder.ContainsSymbol(parentKey))
            {
                builder.AddRelationship(parentKey, RelationshipType.Contains, declaration.Key, Confidence.High, evidence, ExtractionMethod);
            }

            if (declaration.Kind == DomainSymbolKind.Namespace)
            {
                builder.AddRelationship(declaration.ProjectKey, RelationshipType.Contains, declaration.Key, Confidence.High, evidence, ExtractionMethod);
            }

            if (declaration.Kind is DomainSymbolKind.Class or DomainSymbolKind.Interface or DomainSymbolKind.Struct
                or DomainSymbolKind.Enum or DomainSymbolKind.Record or DomainSymbolKind.Test)
            {
                builder.AddRelationship(declaration.ProjectKey, RelationshipType.Defines, declaration.Key, Confidence.High, evidence, ExtractionMethod);
            }

            if (declaration.Symbol is INamedTypeSymbol type)
            {
                AddTypeRelationships(declaration, type, evidence);
            }

            if (declaration.Symbol is IMethodSymbol { OverriddenMethod: { } overridden })
            {
                builder.AddRelationship(declaration.Key, RelationshipType.Overrides, KeyOf(overridden.OriginalDefinition), Confidence.High, evidence, ExtractionMethod);
            }

            foreach (var body in declaration.Body)
            {
                WalkBody(declaration, body);
            }
        }
    }

    private void CollectTree(SyntaxTree tree, SemanticModel model, string relativePath, string projectKey)
    {
        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            switch (node)
            {
                case BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax:
                    Declare(model.GetDeclaredSymbol(node), node, [], model, relativePath, projectKey);
                    break;
                case BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax:
                    Declare(model.GetDeclaredSymbol(node), node, [node], model, relativePath, projectKey);
                    break;
                case VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: FieldDeclarationSyntax field } } declarator:
                    Declare(model.GetDeclaredSymbol(declarator), field, [field.Declaration.Type, declarator], model, relativePath, projectKey);
                    break;
            }
        }
    }

    private void Declare(
        ISymbol? symbol,
        SyntaxNode evidenceNode,
        IReadOnlyList<SyntaxNode> body,
        SemanticModel model,
        string relativePath,
        string projectKey)
    {
        var kind = symbol is null ? null : KindOf(symbol);
        if (symbol is null || symbol.IsImplicitlyDeclared || kind is null)
        {
            return;
        }

        var key = KeyOf(symbol);
        var parentKey = ParentKeyOf(symbol);
        builder.AddSymbol(
            key,
            NameOf(symbol),
            symbol.ToDisplayString(QualifiedNameFormat),
            kind.Value,
            parentKey,
            SignatureOf(symbol),
            AccessibilityOf(symbol),
            Evidence(evidenceNode, relativePath),
            ExtractionMethod);
        _declarations.Add(new Declaration(symbol, key, kind.Value, parentKey, evidenceNode, body, model, relativePath, projectKey));
    }

    private void AddTypeRelationships(Declaration declaration, INamedTypeSymbol type, SourceReference evidence)
    {
        if (type.BaseType is { } baseType && !IsImplicitBase(baseType))
        {
            AddTypeTarget(declaration, baseType, RelationshipType.Inherits, evidence);
        }

        foreach (var contract in type.Interfaces)
        {
            var relationship = type.TypeKind == TypeKind.Interface ? RelationshipType.Inherits : RelationshipType.Implements;
            AddTypeTarget(declaration, contract, relationship, evidence);
        }
    }

    private void AddTypeTarget(Declaration declaration, INamedTypeSymbol target, RelationshipType relationship, SourceReference evidence)
    {
        if (target.TypeKind == TypeKind.Error)
        {
            TryAddDiagnostic(
                AnalysisSeverity.Warning,
                "unresolved-base-type",
                $"A base type or interface of {declaration.Key} could not be resolved.",
                declaration.RelativePath,
                evidence.StartLine);
            return;
        }

        builder.AddRelationship(declaration.Key, relationship, KeyOf(target.OriginalDefinition), Confidence.High, evidence, ExtractionMethod);
    }

    private void WalkBody(Declaration declaration, SyntaxNode root)
    {
        foreach (var node in root.DescendantNodesAndSelf(static candidate => candidate is not BaseTypeDeclarationSyntax && !IsNameof(candidate)))
        {
            switch (node)
            {
                case InvocationExpressionSyntax nameofInvocation when IsNameof(nameofInvocation):
                    break;
                case InvocationExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax:
                    AddCall(declaration, node);
                    break;
                case IdentifierNameSyntax or GenericNameSyntax:
                    AddTypeUse(declaration, node);
                    break;
            }
        }
    }

    private static bool IsNameof(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };

    private void AddCall(Declaration declaration, SyntaxNode node)
    {
        var info = declaration.Model.GetSymbolInfo(node);
        var evidence = Evidence(node, declaration.RelativePath);
        if (info.Symbol is IMethodSymbol method)
        {
            builder.AddRelationship(declaration.Key, RelationshipType.Calls, KeyOf(method.OriginalDefinition), Confidence.High, evidence, ExtractionMethod);
            return;
        }

        var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().ToList();
        if (candidates is [var onlyCandidate])
        {
            builder.AddRelationship(declaration.Key, RelationshipType.Calls, KeyOf(onlyCandidate.OriginalDefinition), Confidence.Low, evidence, ExtractionMethod);
            return;
        }

        TryAddDiagnostic(
            AnalysisSeverity.Warning,
            "unresolved-call",
            $"Call '{Summarize(node)}' in {declaration.Key} did not bind to a method ({candidates.Count} candidates).",
            declaration.RelativePath,
            evidence.StartLine);
    }

    private void AddTypeUse(Declaration declaration, SyntaxNode node)
    {
        var info = declaration.Model.GetSymbolInfo(node);
        if (info.Symbol is INamedTypeSymbol { TypeKind: not TypeKind.Error } target)
        {
            builder.AddRelationship(
                declaration.Key,
                RelationshipType.References,
                KeyOf(target.OriginalDefinition),
                Confidence.High,
                Evidence(node, declaration.RelativePath),
                ExtractionMethod);
            return;
        }

        if (info.Symbol is null or INamedTypeSymbol { TypeKind: TypeKind.Error })
        {
            var evidence = Evidence(node, declaration.RelativePath);
            TryAddDiagnostic(
                AnalysisSeverity.Warning,
                "unresolved-type",
                $"Type reference '{Summarize(node)}' in {declaration.Key} did not bind.",
                declaration.RelativePath,
                evidence.StartLine);
        }
    }

    private void TryAddDiagnostic(AnalysisSeverity severity, string code, string message, string path, int line)
    {
        if (!_diagnosticKeys.Add((path, line, code)))
        {
            return;
        }

        builder.AddDiagnostic(new AnalysisDiagnostic(severity, code, message, path, line));
    }

    private SourceReference Evidence(SyntaxNode node, string relativePath)
    {
        var span = node.GetLocation().GetLineSpan().Span;
        return builder.Reference(relativePath, span.Start.Line + 1, span.End.Line + 1);
    }

    private static DomainSymbolKind? KindOf(ISymbol symbol)
    {
        switch (symbol)
        {
            case INamespaceSymbol:
                return DomainSymbolKind.Namespace;
            case INamedTypeSymbol { IsRecord: true }:
                return DomainSymbolKind.Record;
            case INamedTypeSymbol type:
                return type.TypeKind switch
                {
                    TypeKind.Class => DomainSymbolKind.Class,
                    TypeKind.Struct => DomainSymbolKind.Struct,
                    TypeKind.Interface => DomainSymbolKind.Interface,
                    TypeKind.Enum => DomainSymbolKind.Enum,
                    _ => null,
                };
            case IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor }:
                return DomainSymbolKind.Constructor;
            case IMethodSymbol { MethodKind: MethodKind.Ordinary } method when method.GetAttributes().Any(IsTestAttribute):
                return DomainSymbolKind.Test;
            case IMethodSymbol:
                return DomainSymbolKind.Method;
            case IPropertySymbol:
                return DomainSymbolKind.Property;
            case IFieldSymbol:
                return DomainSymbolKind.Field;
            default:
                return null;
        }
    }

    private static bool IsTestAttribute(AttributeData attribute) =>
        attribute.AttributeClass is { } attributeClass && TestAttributeTypes.Contains(attributeClass.ToDisplayString());

    private static bool IsImplicitBase(INamedTypeSymbol baseType) =>
        baseType.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum;

    private static string KeyOf(ISymbol symbol) =>
        symbol.GetDocumentationCommentId() ?? "S:" + symbol.ToDisplayString(QualifiedNameFormat);

    private static string? ParentKeyOf(ISymbol symbol)
    {
        ISymbol? parent = symbol.ContainingType ?? (ISymbol?)symbol.ContainingNamespace;
        return parent is null or INamespaceSymbol { IsGlobalNamespace: true }
            ? null
            : KeyOf(parent.OriginalDefinition);
    }

    private static string NameOf(ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } constructor
            ? constructor.ContainingType.Name
            : symbol.Name;

    private static string? SignatureOf(ISymbol symbol) =>
        symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol ? symbol.ToDisplayString() : null;

    private static string? AccessibilityOf(ISymbol symbol) =>
        symbol is INamespaceSymbol || symbol.DeclaredAccessibility == Accessibility.NotApplicable
            ? null
            : symbol.DeclaredAccessibility.ToString().ToLowerInvariant();

    private static bool IsGenerated(SyntaxTree tree)
    {
        if (tree.FilePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || tree.FilePath.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return tree.GetText().Lines
            .Take(HeaderLinesToCheck)
            .Any(line => line.ToString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase));
    }

    private static string Summarize(SyntaxNode node)
    {
        var text = node.ToString().ReplaceLineEndings(" ").Trim();
        return text.Length <= MaxSummaryLength ? text : text[..MaxSummaryLength];
    }

    private sealed record Declaration(
        ISymbol Symbol,
        string Key,
        DomainSymbolKind Kind,
        string? ParentKey,
        SyntaxNode Syntax,
        IReadOnlyList<SyntaxNode> Body,
        SemanticModel Model,
        string RelativePath,
        string ProjectKey);
}
