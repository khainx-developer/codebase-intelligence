namespace CodebaseIntelligence.Application.Abstractions.GitHub;

public sealed record PullRequestSnapshot(
    int Number,
    string Title,
    string? Body,
    string State,
    string Author,
    string BaseRef,
    string HeadRef,
    string HeadSha,
    DateTimeOffset? MergedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string HtmlUrl,
    IReadOnlyList<string> CommitShas);
