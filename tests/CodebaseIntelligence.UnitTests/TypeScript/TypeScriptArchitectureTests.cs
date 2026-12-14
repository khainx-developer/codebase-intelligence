using System.Reflection;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.TypeScript;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptArchitectureTests
{
    [Fact]
    public void TypeScript_analyzer_references_only_Abstractions_and_Domain()
    {
        string[] allowed =
        [
            "CodebaseIntelligence.Analysis.Abstractions",
            "CodebaseIntelligence.Domain",
        ];

        var platformReferences = typeof(TypeScriptCodeAnalyzer).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("CodebaseIntelligence.", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(allowed.OrderBy(name => name, StringComparer.Ordinal).ToArray(), platformReferences);

        var abstractions = typeof(CodeExtractionResult).Assembly;
        foreach (var type in abstractions.GetExportedTypes())
        {
            Assert.DoesNotContain("TypeScript", type.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Node", type.Name, StringComparison.OrdinalIgnoreCase);
        }
    }
}
