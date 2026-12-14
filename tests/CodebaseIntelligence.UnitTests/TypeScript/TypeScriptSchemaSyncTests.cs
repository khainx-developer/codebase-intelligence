using System.Text.Json;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptSchemaSyncTests
{
    [Fact]
    public void Schema_enums_equal_the_DTO_enums()
    {
        var schema = LoadSchema();

        Assert.Equal(Sorted(EnumNames(schema, "symbolKind")), DtoNames<SymbolKindDto>());
        Assert.Equal(Sorted(EnumNames(schema, "relationshipType")), DtoNames<RelationshipTypeDto>());
        Assert.Equal(Sorted(EnumNames(schema, "sourceLanguage")), DtoNames<SourceLanguageDto>());
        Assert.Equal(Sorted(EnumNames(schema, "origin")), DtoNames<OriginDto>());
        Assert.Equal(Sorted(EnumNames(schema, "confidence")), DtoNames<ConfidenceDto>());
        Assert.Equal(Sorted(EnumNames(schema, "severity")), DtoNames<SeverityDto>());
    }

    [Fact]
    public void Schema_severity_equals_AnalysisSeverity()
    {
        Assert.Equal(Sorted(EnumNames(LoadSchema(), "severity")), Sorted(Enum.GetNames<AnalysisSeverity>()));
    }

    [Fact]
    public void Schema_names_are_members_of_the_Domain_enums()
    {
        var schema = LoadSchema();

        AssertDefinedIn<SymbolKind>(EnumNames(schema, "symbolKind"));
        AssertDefinedIn<RelationshipType>(EnumNames(schema, "relationshipType"));
        AssertDefinedIn<SourceLanguage>(EnumNames(schema, "sourceLanguage"));
        AssertDefinedIn<Origin>(EnumNames(schema, "origin"));
        AssertDefinedIn<Confidence>(EnumNames(schema, "confidence"));
    }

    [Fact]
    public void Schema_accessibility_equals_the_adapter_values()
    {
        var accessibility = LoadSchema()
            .GetProperty("$defs").GetProperty("symbol").GetProperty("properties").GetProperty("accessibility").GetProperty("enum");
        var values = accessibility.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .ToArray();

        Assert.Equal(Sorted(SymbolAccessibility.Values), Sorted(values));
    }

    private static JsonElement LoadSchema()
    {
        var schemaPath = Path.Combine(TypeScriptTestHost.ToolDirectory, "schema", "extraction.v1.schema.json");
        using var document = JsonDocument.Parse(File.ReadAllText(schemaPath));
        return document.RootElement.Clone();
    }

    private static string[] EnumNames(JsonElement root, string definitionName) =>
        Sorted(root.GetProperty("$defs").GetProperty(definitionName).GetProperty("enum")
            .EnumerateArray()
            .Select(e => e.GetString()!)
            .ToArray());

    private static string[] DtoNames<TEnum>() where TEnum : struct, Enum => Sorted(Enum.GetNames<TEnum>());

    private static void AssertDefinedIn<TEnum>(string[] schemaNames) where TEnum : struct, Enum
    {
        var domainNames = Enum.GetNames<TEnum>();
        foreach (var name in schemaNames)
        {
            Assert.Contains(name, domainNames);
        }
    }

    private static string[] Sorted(IEnumerable<string> names) => names.OrderBy(n => n, StringComparer.Ordinal).ToArray();
}
