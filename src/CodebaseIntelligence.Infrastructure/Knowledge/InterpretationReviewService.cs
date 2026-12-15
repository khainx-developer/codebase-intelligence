using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Knowledge;

internal sealed class InterpretationReviewService(AppDbContext db, TimeProvider time) : IInterpretationReviewService
{
    public async Task<ReviewResult> AcceptAsync(WorkspaceId ws, InterpretationId id, string reviewer, CancellationToken ct)
    {
        var row = await db.AiInterpretations.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (row is null || row.WorkspaceId != ws)
        {
            return new ReviewResult(false, "Not found.");
        }

        row.Status = InterpretationStatus.Accepted;
        row.ReviewedAt = time.GetUtcNow();
        row.ReviewedBy = reviewer;
        await db.SaveChangesAsync(ct);
        return new ReviewResult(true, null);
    }

    public async Task<ReviewResult> RejectAsync(WorkspaceId ws, InterpretationId id, string reviewer, CancellationToken ct)
    {
        var row = await db.AiInterpretations.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (row is null || row.WorkspaceId != ws)
        {
            return new ReviewResult(false, "Not found.");
        }

        row.Status = InterpretationStatus.Rejected;
        row.ReviewedAt = time.GetUtcNow();
        row.ReviewedBy = reviewer;
        await db.SaveChangesAsync(ct);
        return new ReviewResult(true, null);
    }
}
