using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Knowledge;

internal sealed class InterpretationStore(AppDbContext db) : IInterpretationStore
{
    public async Task<bool> UpsertAsync(AiInterpretation row, CancellationToken ct)
    {
        var existing = await db.AiInterpretations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(i => i.Id == row.Id, ct);
        if (existing is not null)
        {
            existing.Summary = row.Summary;
            existing.DetailsJson = row.DetailsJson;
            existing.Evidence = row.Evidence;
            existing.KnowledgeVersion = row.KnowledgeVersion;
            existing.CommitSha = row.CommitSha;
            existing.GeneratedAt = row.GeneratedAt;
            await db.SaveChangesAsync(ct);
            return false;
        }

        db.AiInterpretations.Add(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<AiInterpretation>> ListAsync(
        WorkspaceId ws,
        RepositoryId? repo,
        InterpretationSubjectKind? kind,
        bool includeProposed,
        CancellationToken ct)
    {
        var query = db.AiInterpretations.IgnoreQueryFilters().Where(i => i.WorkspaceId == ws);
        if (repo is not null)
        {
            query = query.Where(i => i.RepositoryId == repo);
        }

        if (kind is not null)
        {
            query = query.Where(i => i.SubjectKind == kind);
        }

        if (!includeProposed)
        {
            query = query.Where(i => i.Status == InterpretationStatus.Accepted);
        }

        return await query.OrderBy(i => i.GeneratedAt).ToListAsync(ct);
    }
}
