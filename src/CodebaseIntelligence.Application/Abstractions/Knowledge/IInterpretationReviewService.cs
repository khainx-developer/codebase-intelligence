using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public sealed record ReviewResult(bool Ok, string? Error);

public interface IInterpretationReviewService
{
    Task<ReviewResult> AcceptAsync(WorkspaceId ws, InterpretationId id, string reviewer, CancellationToken ct);

    Task<ReviewResult> RejectAsync(WorkspaceId ws, InterpretationId id, string reviewer, CancellationToken ct);
}
