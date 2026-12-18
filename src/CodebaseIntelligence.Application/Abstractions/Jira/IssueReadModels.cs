using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Jira;

public sealed record IssueRow(
    IssueId Id,
    string Key,
    string ProjectKey,
    string IssueType,
    string Status,
    string Summary,
    string Description,
    string SourceUrl,
    DateTimeOffset FetchedVersion,
    Origin Origin);

public sealed record AcceptanceCriterionRow(
    AcceptanceCriterionId Id,
    int Ordinal,
    string Text,
    string Key,
    string SourceUrl,
    DateTimeOffset FetchedVersion,
    Origin Origin);

public sealed record IssueCommentRow(IssueCommentId Id, string JiraCommentId, string Author, DateTimeOffset CreatedAt, string Body);

public sealed record RequirementSearchFilter(string? ProjectKey, string? Status);

public enum RequirementSourceType
{
    Issue = 0,
    AcceptanceCriterion = 1,
}

/// <summary>Keyset position after a hit: score descending, then source type, then id.</summary>
public sealed record RequirementCursor(float Score, int SourceOrdinal, Guid Id);

/// <param name="Id">The issue id for an issue hit, the criterion id for a criterion hit.</param>
/// <param name="MatchedField">key, summary, description, comment or acceptance_criterion.</param>
public sealed record RequirementHitRow(
    RequirementSourceType SourceType,
    Guid Id,
    string IssueKey,
    string Title,
    string Snippet,
    float Score,
    string MatchedField);
