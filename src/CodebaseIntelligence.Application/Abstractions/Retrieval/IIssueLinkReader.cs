using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

/// <summary>A stored edge as the issue-context and related-issue services need it, with its provenance.</summary>
/// <param name="TargetPath">Path of the target file when the target is a file; null otherwise.</param>
/// <param name="TargetCommitSha">Commit of the target file's current span; null when the target is not a file.</param>
public sealed record LinkEdgeRow(
    RelationshipId Id,
    EntityKind SourceKind,
    Guid SourceId,
    RelationshipType Type,
    EntityKind? TargetKind,
    Guid? TargetId,
    string? TargetExternalKey,
    Origin Origin,
    RepositoryId? RepositoryId,
    SourceEvidence Evidence,
    LinkEvidence? LinkEvidence,
    string? TargetPath,
    string? TargetCommitSha);

/// <summary>Edge reads for issue context. Sibling of <c>IRelationshipReader</c>, which only returns symbol edges.</summary>
public interface IIssueLinkReader
{
    /// <summary>
    /// Edges in both directions: issue as source or as target, plus edges that still name one of
    /// <paramref name="keys"/> as an unresolved external key. Ordered by id, at most <paramref name="take"/> rows.
    /// </summary>
    Task<IReadOnlyList<LinkEdgeRow>> GetIssueEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<IssueId> issues,
        IReadOnlyCollection<string> keys,
        int take,
        CancellationToken ct);

    /// <summary>Edges of the given types whose source is one of <paramref name="sourceIds"/>. Ordered by id, at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<LinkEdgeRow>> GetOutgoingEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<Guid> sourceIds,
        IReadOnlyCollection<RelationshipType> types,
        int take,
        CancellationToken ct);
}
