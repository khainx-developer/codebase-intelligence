using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class Repository
{
    public required RepositoryId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required string Name { get; set; }

    /// <summary>Remote URL or local filesystem path the Git connector clones/reads.</summary>
    public required string Location { get; set; }
    public string DefaultBranch { get; set; } = "main";

    /// <summary>Commit of the most recently published knowledge version; the incremental-update checkpoint.</summary>
    public string? LastIndexedCommit { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}
