using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class AiInterpretation
{
    public required InterpretationId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required RepositoryId RepositoryId { get; init; }
    public required InterpretationSubjectKind SubjectKind { get; init; }
    public SymbolId? SubjectSymbolId { get; init; }
    public required Origin Origin { get; init; }
    public required string Model { get; init; }
    public required string PromptId { get; init; }
    public required string PromptVersion { get; init; }
    public required string InputHash { get; init; }
    public required string Summary { get; set; }
    public required string DetailsJson { get; set; }
    public required IReadOnlyList<EvidenceRef> Evidence { get; set; }
    public required long KnowledgeVersion { get; set; }
    public required string CommitSha { get; set; }
    public required InterpretationStatus Status { get; set; }
    public required DateTimeOffset GeneratedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
}
