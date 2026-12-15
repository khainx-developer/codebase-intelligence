using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Audit;

public sealed record ToolCallAuditEntry(
    WorkspaceId WorkspaceId,
    ApiKeyId ApiKeyId,
    string ToolName,
    ToolCallOutcome Outcome,
    string ArgumentsJson,
    int DurationMs,
    DateTimeOffset OccurredAt);

public interface IAuditLog
{
    Task WriteAsync(ToolCallAuditEntry entry, CancellationToken ct);
}
