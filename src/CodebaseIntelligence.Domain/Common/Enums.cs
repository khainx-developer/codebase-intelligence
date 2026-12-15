namespace CodebaseIntelligence.Domain.Common;

public enum EntityKind
{
    Repository,
    File,
    Symbol,
}

public enum SourceLanguage
{
    Unknown,
    CSharp,
    TypeScript,
    JavaScript,
    Markdown,
    Json,
    Xml,
    Yaml,
}

public enum SymbolKind
{
    Project,
    Module,
    Namespace,
    Class,
    Interface,
    Struct,
    Enum,
    Record,
    Function,
    Method,
    Constructor,
    Property,
    Field,
    Parameter,
    Endpoint,
    Test,
    Package,
}

public enum RelationshipType
{
    Contains,
    Defines,
    Calls,
    References,
    Implements,
    Inherits,
    Overrides,
    DependsOn,
    Imports,
    Exposes,
    Tests,
}

/// <summary>How a piece of knowledge came to exist. Facts and AI interpretations are never mixed.</summary>
public enum Origin
{
    Deterministic,
    SourceLink,
    AiInferred,
}

public enum Confidence
{
    Low,
    Medium,
    High,
}

public enum KnowledgeVersionStatus
{
    Building,
    Published,
    Failed,
}

public enum IngestionJobType
{
    FullIndex,
    IncrementalIndex,
}

public enum IngestionJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

public enum IngestionPhase
{
    None,
    Fetching,
    Enumerating,
    Upserting,
    Closing,
    Analyzing,
    Publishing,
}

public enum ToolCallOutcome
{
    Ok,
    NotFound,
    Invalid,
    Error,
}

public enum ChunkKind
{
    Symbol,
    DocSection,
}

public enum InterpretationStatus
{
    Proposed,
    Accepted,
    Rejected,
}

public enum InterpretationSubjectKind
{
    Repository,
    Module,
}
