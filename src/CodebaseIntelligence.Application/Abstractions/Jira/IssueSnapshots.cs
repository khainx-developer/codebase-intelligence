namespace CodebaseIntelligence.Application.Abstractions.Jira;

/// <summary>Normalised Jira issue handed from the connector to storage. No vendor DTOs cross this boundary.</summary>
public sealed record IssueSnapshot(
    string Key,
    string ProjectKey,
    string IssueType,
    string Status,
    string Summary,
    string Description,
    string SourceUrl,
    DateTimeOffset Updated,
    IReadOnlyList<string> AcceptanceCriteria,
    IReadOnlyList<IssueCommentSnapshot> Comments,
    string? EpicKey,
    string? ParentKey,
    IReadOnlyList<IssueLinkSnapshot> Links);

public sealed record IssueCommentSnapshot(string JiraCommentId, string Author, DateTimeOffset Created, string Body);

public sealed record IssueLinkSnapshot(string TargetKey, string LinkType);
