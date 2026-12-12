using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>One publication of a repository's knowledge at a commit. <see cref="Number"/> increases per repository.</summary>
public sealed class KnowledgeVersion
{
    public required KnowledgeVersionId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required int Number { get; init; }
    public required string CommitSha { get; init; }
    public KnowledgeVersionStatus Status { get; set; } = KnowledgeVersionStatus.Building;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? PublishedAt { get; set; }
}
