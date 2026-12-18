using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Jira;

/// <summary>Read side of the Jira tables. Every method is scoped to the workspace; a foreign or missing row is simply absent.</summary>
public interface IIssueReader
{
    Task<IssueRow?> GetByKeyAsync(WorkspaceId ws, string key, CancellationToken ct);

    Task<IReadOnlyList<IssueRow>> GetByKeysAsync(WorkspaceId ws, IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>Relationship edges name issues by id, so edge targets are resolved by id rather than key.</summary>
    Task<IReadOnlyList<IssueRow>> GetByIdsAsync(WorkspaceId ws, IReadOnlyCollection<IssueId> ids, CancellationToken ct);

    Task<IReadOnlyList<AcceptanceCriterionRow>> GetCriteriaAsync(WorkspaceId ws, IssueId issue, CancellationToken ct);

    /// <summary>Oldest first, at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<IssueCommentRow>> GetCommentsAsync(WorkspaceId ws, IssueId issue, int take, CancellationToken ct);

    /// <summary>
    /// Full-text search over summary, description, acceptance criteria and comments, ordered by score descending,
    /// then source type, then id. <paramref name="exactKey"/> puts that issue first even when its text does not match.
    /// </summary>
    Task<IReadOnlyList<RequirementHitRow>> SearchAsync(
        WorkspaceId ws,
        RequirementSearchFilter filter,
        string tsQuery,
        string? exactKey,
        RequirementCursor? after,
        int take,
        CancellationToken ct);
}
