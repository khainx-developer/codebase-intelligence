using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>
/// The GitHub repository whose pull requests are read for one platform repository. The personal access token is not
/// stored here; it lives in the local secret store under <see cref="SecretName"/> (ADR 0037).
/// </summary>
public sealed class GitHubSource
{
    public required GitHubSourceId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required string Owner { get; set; }
    public required string Name { get; set; }
    public required bool Enabled { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }

    public string SecretName => GitHubSourceSecrets.NameFor(Id);
}

public static class GitHubSourceSecrets
{
    public static string NameFor(GitHubSourceId id) => "github-source/" + id;
}
