using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>
/// One Jira project on one site, read with one account. The API token is not stored here; it lives in the
/// local secret store under <see cref="SecretName"/> (ADR 0035).
/// </summary>
public sealed class JiraSource
{
    public required JiraSourceId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }

    /// <summary>Absolute https URL of the Jira Cloud site.</summary>
    public required string SiteUrl { get; set; }
    public required string Email { get; set; }
    public required string ProjectKey { get; init; }

    /// <summary>Custom field id of "Acceptance Criteria" on this site; empty when the site has none to read.</summary>
    public required string AcceptanceCriteriaFieldId { get; set; }
    public required bool Enabled { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }

    public string SecretName => JiraSourceSecrets.NameFor(Id);
}

public static class JiraSourceSecrets
{
    public static string NameFor(JiraSourceId id) => "jira-source/" + id;
}
