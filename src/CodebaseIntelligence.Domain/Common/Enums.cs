namespace CodebaseIntelligence.Domain.Common;

public enum EntityKind
{
    Repository,
    File,
    Symbol,
    Issue,

    // Link sources. Branches have no entity row; commits and pull requests have rows (ADR 0036, 0037) whose ids are the LinkSourceIds values.
    Commit,
    Branch,
    PullRequest,
    Document,
    Section,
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

    // Jira edges run outward from the issue that holds the reference: its epic, its parent, a linked issue.
    EpicOf,
    ParentOf,
    LinksTo,

    // Explicit links: a source states a Jira key or a repository file path outright.
    MentionsIssue,
    MentionsFile,

    // Candidate link: an issue and a file that one document section names together. Never a fact; see Origin.Candidate.
    RelatesToFile,
}

/// <summary>How a piece of knowledge came to exist. Facts and AI interpretations are never mixed.</summary>
public enum Origin
{
    Deterministic,
    SourceLink,
    AiInferred,

    /// <summary>Deterministic fact read from a non-Git source system such as Jira.</summary>
    SourceSystem,

    /// <summary>Heuristic proposal that two things may be related. Not a fact and not AI output; it has a review status.</summary>
    Candidate,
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

/// <summary>Review state of a candidate link. A candidate starts Proposed and only a person moves it on.</summary>
public enum LinkReviewStatus
{
    Proposed,
    Accepted,
    Rejected,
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

public enum GitFileChangeType
{
    Added,
    Modified,
    Deleted,
    Renamed,
    Copied,
    TypeChanged,
}

public static class GitFileChangeTypes
{
    /// <summary>Maps the leading letter of a git name-status code (A, M, D, R100, C75, T). Unknown codes are null.</summary>
    public static GitFileChangeType? FromStatus(string status) =>
        status.Length == 0 ? null : status[0] switch
        {
            'A' => GitFileChangeType.Added,
            'M' => GitFileChangeType.Modified,
            'D' => GitFileChangeType.Deleted,
            'R' => GitFileChangeType.Renamed,
            'C' => GitFileChangeType.Copied,
            'T' => GitFileChangeType.TypeChanged,
            _ => null,
        };
}
