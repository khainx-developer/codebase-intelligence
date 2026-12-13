using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class SourceFile
{
    /// <summary>Version-span identity; one row per span, not per path. See ADR 0007.</summary>
    public required FileId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }

    /// <summary>Repository-relative, forward-slash path.</summary>
    public required string Path { get; set; }
    public SourceLanguage Language { get; set; }
    public required string ContentHash { get; set; }
    public long SizeBytes { get; set; }
    public required string CommitSha { get; set; }

    /// <summary>Knowledge version in which this file first appeared / was last absent. Null <see cref="ValidToVersion"/> means current.</summary>
    public required int ValidFromVersion { get; set; }
    public int? ValidToVersion { get; set; }
}
