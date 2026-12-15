using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Access;

public sealed class ToolCallAudit
{
    public required ToolCallAuditId Id { get; init; }
    public required WorkspaceId WorkspaceId { get; init; }
    public required ApiKeyId ApiKeyId { get; init; }
    public required string ToolName { get; init; }
    public required ToolCallOutcome Outcome { get; init; }
    public required string ArgumentsJson { get; init; }
    public required int DurationMs { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}
