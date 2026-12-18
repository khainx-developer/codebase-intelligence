using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>A Markdown file as last ingested. Rows are deactivated when the file disappears, never deleted.</summary>
public sealed class Document
{
    public required DocumentId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }

    /// <summary>Relative to the configured repository root, with forward slashes.</summary>
    public required string SourcePath { get; init; }

    /// <summary>Lowercase hex SHA-256 of the normalized text.</summary>
    public required string ContentHash { get; set; }

    /// <summary>Starts at 1 and rises by 1 whenever the content hash changes.</summary>
    public required int Version { get; set; }
    public bool IsActive { get; set; } = true;
    public Origin Origin { get; set; } = Origin.SourceSystem;
}
