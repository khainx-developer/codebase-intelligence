using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

/// <summary>
/// Typed edge between entities. The target is either a known entity (<see cref="TargetKind"/>/<see cref="TargetId"/>)
/// or an unresolved/external reference identified by <see cref="TargetExternalKey"/> (e.g. a framework type).
/// </summary>
public sealed class Relationship
{
    public required RelationshipId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }

    /// <summary>Owning repository; null for cross-repository links.</summary>
    public RepositoryId? RepositoryId { get; init; }

    public required EntityKind SourceKind { get; init; }
    public required Guid SourceId { get; init; }
    public required RelationshipType Type { get; init; }
    public EntityKind? TargetKind { get; init; }
    public Guid? TargetId { get; init; }
    public string? TargetExternalKey { get; init; }

    public required Origin Origin { get; set; }
    public required Confidence Confidence { get; set; }
    public required SourceEvidence Evidence { get; set; }

    /// <summary>Set on, and required for, <see cref="Common.Origin.SourceLink"/> rows; null otherwise.</summary>
    public LinkEvidence? LinkEvidence { get; init; }

    /// <summary>Set on, and required for, <see cref="Common.Origin.Candidate"/> rows; never High.</summary>
    public Confidence? CandidateConfidence { get; init; }

    /// <summary>Set on, and required for, <see cref="Common.Origin.Candidate"/> rows.</summary>
    public LinkReviewStatus? CandidateStatus { get; init; }
    public required string ExtractionMethod { get; set; }
    public required string AnalyzerVersion { get; set; }

    public required int ValidFromVersion { get; set; }
    public int? ValidToVersion { get; set; }
}
