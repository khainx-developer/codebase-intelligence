using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class AcceptanceCriterion
{
    public required AcceptanceCriterionId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required IssueId IssueId { get; init; }
    public required int Ordinal { get; init; }
    public required string Text { get; set; }

    /// <summary>The owning issue's Jira key; this is the evidence for the criterion.</summary>
    public required string Key { get; set; }
    public required string SourceUrl { get; set; }
    public required DateTimeOffset FetchedVersion { get; set; }
    public Origin Origin { get; set; } = Origin.SourceSystem;
}
