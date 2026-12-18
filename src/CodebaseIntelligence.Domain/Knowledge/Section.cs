using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>One heading-delimited part of a document. Sections are replaced when the document changes, never updated.</summary>
public sealed class Section
{
    public required SectionId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required DocumentId DocumentId { get; init; }

    /// <summary>Copied from the document so a section carries its own provenance.</summary>
    public required RepositoryId RepositoryId { get; init; }
    public required string SourcePath { get; init; }
    public required string ContentHash { get; init; }
    public required int Version { get; init; }
    public Origin Origin { get; init; } = Origin.SourceSystem;

    /// <summary>Zero-based position among the emitted sections.</summary>
    public required int Ordinal { get; init; }
    public int? ParentOrdinal { get; init; }

    /// <summary>0 for the root section, 1 to 6 for an ATX heading level.</summary>
    public required int Level { get; init; }

    /// <summary>Empty for the root section.</summary>
    public required string Title { get; init; }

    /// <summary>The section's own body only, not its children's.</summary>
    public required string Text { get; init; }

    /// <summary>1-based, inclusive; the heading line (line 1 for the root section).</summary>
    public required int StartLine { get; init; }

    /// <summary>1-based, inclusive; the line before the next heading of any level, or the last line.</summary>
    public required int EndLine { get; init; }
}
