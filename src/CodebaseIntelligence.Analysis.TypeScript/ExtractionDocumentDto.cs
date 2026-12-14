using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodebaseIntelligence.Analysis.TypeScript;

internal sealed class ExtractionDocumentDto
{
    [JsonRequired]
    public int SchemaVersion { get; init; }

    [JsonRequired]
    public string AnalyzerVersion { get; init; } = string.Empty;

    [JsonRequired]
    public List<SymbolDto> Symbols { get; init; } = [];

    [JsonRequired]
    public List<RelationshipDto> Relationships { get; init; } = [];

    [JsonRequired]
    public List<DiagnosticDto> Diagnostics { get; init; } = [];

    internal static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };
}

internal sealed class SymbolDto
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string QualifiedName { get; init; } = string.Empty;
    public SymbolKindDto Kind { get; init; }
    public SourceLanguageDto Language { get; init; }
    public string? ParentKey { get; init; }
    public string? Signature { get; init; }
    public string? Accessibility { get; init; }
    public EvidenceDto Evidence { get; init; } = new();
    public string ExtractionMethod { get; init; } = string.Empty;
}

internal sealed class RelationshipDto
{
    public string SourceKey { get; init; } = string.Empty;
    public RelationshipTypeDto Type { get; init; }
    public string TargetKey { get; init; } = string.Empty;
    public OriginDto Origin { get; init; }
    public ConfidenceDto Confidence { get; init; }
    public EvidenceDto Evidence { get; init; } = new();
    public string ExtractionMethod { get; init; } = string.Empty;
}

internal sealed class DiagnosticDto
{
    public SeverityDto Severity { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? Path { get; init; }
    public int? Line { get; init; }
}

internal sealed class EvidenceDto
{
    public string Path { get; init; } = string.Empty;
    public int StartLine { get; init; }
    public int EndLine { get; init; }
}

[JsonConverter(typeof(StrictEnumConverter<SymbolKindDto>))]
internal enum SymbolKindDto
{
    Module,
    Function,
    Class,
    Constructor,
    Method,
    Property,
    Project,
    Package,
}

[JsonConverter(typeof(StrictEnumConverter<SourceLanguageDto>))]
internal enum SourceLanguageDto
{
    TypeScript,
    JavaScript,
    Unknown,
}

[JsonConverter(typeof(StrictEnumConverter<RelationshipTypeDto>))]
internal enum RelationshipTypeDto
{
    Contains,
    Imports,
    Calls,
    DependsOn,
}

[JsonConverter(typeof(StrictEnumConverter<OriginDto>))]
internal enum OriginDto
{
    Deterministic,
}

[JsonConverter(typeof(StrictEnumConverter<ConfidenceDto>))]
internal enum ConfidenceDto
{
    High,
    Medium,
    Low,
}

[JsonConverter(typeof(StrictEnumConverter<SeverityDto>))]
internal enum SeverityDto
{
    Info,
    Warning,
    Error,
}
