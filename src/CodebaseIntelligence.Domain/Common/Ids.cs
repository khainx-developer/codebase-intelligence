using System.Globalization;

namespace CodebaseIntelligence.Domain.Common;

public readonly record struct WorkspaceId(Guid Value)
{
    public static WorkspaceId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public readonly record struct RepositoryId(Guid Value)
{
    public static RepositoryId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public readonly record struct KnowledgeVersionId(Guid Value)
{
    public static KnowledgeVersionId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public readonly record struct IngestionJobId(Guid Value)
{
    public static IngestionJobId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public readonly record struct ApiKeyId(Guid Value)
{
    public static ApiKeyId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

public readonly record struct ToolCallAuditId(Guid Value)
{
    public static ToolCallAuditId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: repository + normalized path + ValidFromVersion; identifies one version span.</summary>
public readonly record struct FileId(Guid Value)
{
    public static FileId For(RepositoryId repository, string path, int validFromVersion) =>
        new(DeterministicId.From(
            "file",
            repository.ToString(),
            DeterministicId.NormalizePath(path),
            validFromVersion.ToString(CultureInfo.InvariantCulture)));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: derived from repository + symbol key (see ADR 0004).</summary>
public readonly record struct SymbolId(Guid Value)
{
    public static SymbolId For(RepositoryId repository, string symbolKey) =>
        new(DeterministicId.From("symbol", repository.ToString(), symbolKey));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: derived from source, relationship type and target.</summary>
public readonly record struct RelationshipId(Guid Value)
{
    public static RelationshipId For(EntityKind sourceKind, Guid sourceId, RelationshipType type, EntityKind? targetKind, Guid? targetId, string? targetExternalKey) =>
        new(DeterministicId.From(
            "relationship",
            sourceKind.ToString(),
            sourceId.ToString(),
            type.ToString(),
            targetKind?.ToString() ?? string.Empty,
            targetId?.ToString() ?? string.Empty,
            targetExternalKey ?? string.Empty));

    /// <summary>
    /// Id of an explicit link. It never depends on whether the target is resolved, so a Jira key that resolves later
    /// keeps the same row. <paramref name="sourceVersion"/> is the document version, or null for git sources
    /// (the commit sha is already inside <paramref name="sourceId"/>).
    /// </summary>
    public static RelationshipId ForLink(
        WorkspaceId workspace,
        EntityKind sourceKind,
        Guid sourceId,
        int? sourceVersion,
        RelationshipType type,
        string targetKey) =>
        new(DeterministicId.From(
            "relationship-link",
            workspace.ToString(),
            sourceKind.ToString(),
            sourceId.ToString(),
            sourceVersion?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            type.ToString(),
            targetKey));

    public override string ToString() => Value.ToString();
}

public readonly record struct ChunkId(Guid Value)
{
    public static ChunkId For(
        RepositoryId repository,
        ChunkKind kind,
        string symbolIdOrNormalizedPath,
        string? headingPathOrOccurrence,
        int partIndex) =>
        new(DeterministicId.From(
            "chunk",
            repository.ToString(),
            kind.ToString(),
            symbolIdOrNormalizedPath,
            headingPathOrOccurrence ?? string.Empty,
            partIndex.ToString(CultureInfo.InvariantCulture)));

    public override string ToString() => Value.ToString();
}

public readonly record struct InterpretationId(Guid Value)
{
    public static InterpretationId For(string subjectKey, string promptId, string promptVersion, string inputHash) =>
        new(DeterministicId.From("interpretation", subjectKey, promptId, promptVersion, inputHash));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: workspace + Jira issue key.</summary>
public readonly record struct IssueId(Guid Value)
{
    public static IssueId For(WorkspaceId workspace, string jiraKey) =>
        new(DeterministicId.From("issue", workspace.ToString(), jiraKey));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: issue + zero-based position in the Acceptance Criteria field.</summary>
public readonly record struct AcceptanceCriterionId(Guid Value)
{
    public static AcceptanceCriterionId For(IssueId issue, int ordinal) =>
        new(DeterministicId.From("acceptance-criterion", issue.ToString(), ordinal.ToString(CultureInfo.InvariantCulture)));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: issue + Jira comment id.</summary>
public readonly record struct IssueCommentId(Guid Value)
{
    public static IssueCommentId For(IssueId issue, string jiraCommentId) =>
        new(DeterministicId.From("issue-comment", issue.ToString(), jiraCommentId));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: workspace + repository + normalized source path.</summary>
public readonly record struct DocumentId(Guid Value)
{
    public static DocumentId For(WorkspaceId workspace, RepositoryId repository, string sourcePath) =>
        new(DeterministicId.From("document", workspace.ToString(), repository.ToString(), DeterministicId.NormalizePath(sourcePath)));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: document + zero-based position among the document's emitted sections.</summary>
public readonly record struct SectionId(Guid Value)
{
    public static SectionId For(DocumentId document, int ordinal) =>
        new(DeterministicId.From("section", document.ToString(), ordinal.ToString(CultureInfo.InvariantCulture)));

    public override string ToString() => Value.ToString();
}

/// <summary>A configured Jira source (one site, one account, one project). Random: its secret is keyed by it.</summary>
public readonly record struct JiraSourceId(Guid Value)
{
    public static JiraSourceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: the same value as <see cref="LinkSourceIds.ForCommit"/>, so link evidence and the row agree.</summary>
public readonly record struct GitCommitId(Guid Value)
{
    public static GitCommitId For(RepositoryId repository, string sha) =>
        new(LinkSourceIds.ForCommit(repository.ToString(), sha));

    public override string ToString() => Value.ToString();
}

/// <summary>Deterministic: the same value as <see cref="LinkSourceIds.ForPullRequest"/>.</summary>
public readonly record struct PullRequestId(Guid Value)
{
    public static PullRequestId For(RepositoryId repository, int number) =>
        new(LinkSourceIds.ForPullRequest(repository.ToString(), number));

    public override string ToString() => Value.ToString();
}

/// <summary>A configured GitHub source for one repository. Random: its secret is keyed by it.</summary>
public readonly record struct GitHubSourceId(Guid Value)
{
    public static GitHubSourceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
