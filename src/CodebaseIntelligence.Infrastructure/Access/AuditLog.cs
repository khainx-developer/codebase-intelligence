using CodebaseIntelligence.Application.Abstractions.Audit;
using CodebaseIntelligence.Domain.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Access;

internal sealed class AuditLog(AppDbContext db) : IAuditLog
{
    public async Task WriteAsync(ToolCallAuditEntry entry, CancellationToken ct)
    {
        var entity = new ToolCallAudit
        {
            Id = ToolCallAuditId.New(),
            WorkspaceId = entry.WorkspaceId,
            ApiKeyId = entry.ApiKeyId,
            ToolName = entry.ToolName,
            Outcome = entry.Outcome,
            ArgumentsJson = entry.ArgumentsJson,
            DurationMs = entry.DurationMs,
            OccurredAt = entry.OccurredAt,
        };

        db.ToolCallAudits.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            db.Entry(entity).State = EntityState.Detached;
            throw;
        }
    }
}
