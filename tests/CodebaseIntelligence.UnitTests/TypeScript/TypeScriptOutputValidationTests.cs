using System.Text.Json;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptOutputValidationTests
{
    public static TheoryData<string> InvalidStubs => new()
    {
        "bad-json-stub.js",
        "missing-field-stub.js",
        "unknown-kind-stub.js",
        "unknown-type-stub.js",
        "bad-range-stub.js",
        "orphan-source-stub.js",
        "bad-accessibility-stub.js",
        "lowercase-enum-stub.js",
    };

    [Theory]
    [MemberData(nameof(InvalidStubs))]
    public async Task Invalid_output_is_rejected_as_a_whole(string stub)
    {
        var analyzer = TypeScriptTestHost.CreateAnalyzer(options =>
            options.ToolScriptPath = TypeScriptTestHost.StubPath(stub));

        var result = await analyzer.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            CancellationToken.None);

        Assert.Empty(result.Symbols);
        Assert.Empty(result.Relationships);
        Assert.Contains(result.Diagnostics, d => d.Severity == AnalysisSeverity.Error && d.Code == "invalid-output");
    }

    public static TheoryData<string, string> LowercaseEnumFields => new()
    {
        { "kind", "function" },
        { "kind", "FUNCTION" },
        { "type", "calls" },
        { "confidence", "high" },
        { "severity", "error" },
        { "origin", "deterministic" },
        { "language", "typescript" },
    };

    [Theory]
    [MemberData(nameof(LowercaseEnumFields))]
    public void Lowercase_enum_names_are_rejected(string propertyName, string invalidValue)
    {
        var json = ReplaceJsonStringProperty(MinimalValidDocumentJson, propertyName, invalidValue);
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ExtractionDocumentDto>(json, ExtractionDocumentDto.SerializerOptions));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("\"1\"")]
    public void Integer_and_numeric_string_enums_are_rejected(string kindJsonValue)
    {
        var json = MinimalValidDocumentJson.Replace("\"kind\": \"Function\"", $"\"kind\": {kindJsonValue}", StringComparison.Ordinal);
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ExtractionDocumentDto>(json, ExtractionDocumentDto.SerializerOptions));
    }

    [Fact]
    public void Exact_enum_names_are_accepted()
    {
        var document = JsonSerializer.Deserialize<ExtractionDocumentDto>(
            MinimalValidDocumentJson,
            ExtractionDocumentDto.SerializerOptions);
        Assert.NotNull(document);
        Assert.Equal(SymbolKindDto.Function, document!.Symbols[0].Kind);
        Assert.Equal(RelationshipTypeDto.Calls, document.Relationships[0].Type);
        Assert.Equal(ConfidenceDto.High, document.Relationships[0].Confidence);
        Assert.Equal(SeverityDto.Warning, document.Diagnostics[0].Severity);
        Assert.Equal(OriginDto.Deterministic, document.Relationships[0].Origin);
        Assert.Equal(SourceLanguageDto.TypeScript, document.Symbols[0].Language);
    }

    private static string ReplaceJsonStringProperty(string json, string propertyName, string newValue)
    {
        var original = propertyName switch
        {
            "kind" => "\"kind\": \"Function\"",
            "type" => "\"type\": \"Calls\"",
            "confidence" => "\"confidence\": \"High\"",
            "severity" => "\"severity\": \"Warning\"",
            "origin" => "\"origin\": \"Deterministic\"",
            "language" => "\"language\": \"TypeScript\"",
            _ => throw new ArgumentOutOfRangeException(nameof(propertyName)),
        };
        return json.Replace(original, $"\"{propertyName}\": \"{newValue}\"", StringComparison.Ordinal);
    }

    private const string MinimalValidDocumentJson = """
        {
          "schemaVersion": 1,
          "analyzerVersion": "test",
          "symbols": [
            {
              "key": "module:a.ts",
              "name": "a.ts",
              "qualifiedName": "a.ts",
              "kind": "Function",
              "language": "TypeScript",
              "parentKey": "module:a.ts",
              "signature": null,
              "accessibility": null,
              "evidence": { "path": "a.ts", "startLine": 1, "endLine": 1 },
              "extractionMethod": "typescript-syntax"
            }
          ],
          "relationships": [
            {
              "sourceKey": "module:a.ts",
              "type": "Calls",
              "targetKey": "ts:a.ts#f",
              "origin": "Deterministic",
              "confidence": "High",
              "evidence": { "path": "a.ts", "startLine": 1, "endLine": 1 },
              "extractionMethod": "typescript-checker"
            }
          ],
          "diagnostics": [
            {
              "severity": "Warning",
              "code": "test",
              "message": "test",
              "path": "a.ts",
              "line": 1
            }
          ]
        }
        """;
}
