using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Jira;

internal sealed class JiraSourceStore(AppDbContext db) : IJiraSourceStore
{
    public async Task<IReadOnlyList<JiraSource>> ListAsync(WorkspaceId workspace, CancellationToken ct) =>
        await db.JiraSources.AsNoTracking()
            .Where(s => s.WorkspaceId == workspace)
            .OrderBy(s => s.ProjectKey)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<JiraSource>> ListEnabledAsync(CancellationToken ct) =>
        await db.JiraSources.AsNoTracking()
            .Where(s => s.Enabled)
            .OrderBy(s => s.WorkspaceId).ThenBy(s => s.ProjectKey)
            .ToListAsync(ct);

    public async Task<JiraSource?> GetAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct) =>
        await db.JiraSources.FirstOrDefaultAsync(s => s.WorkspaceId == workspace && s.Id == id, ct);

    public Task<bool> ProjectKeyExistsAsync(WorkspaceId workspace, string projectKey, CancellationToken ct) =>
        db.JiraSources.AnyAsync(s => s.WorkspaceId == workspace && s.ProjectKey == projectKey, ct);

    public async Task AddAsync(JiraSource source, CancellationToken ct)
    {
        db.JiraSources.Add(source);
        await db.SaveChangesAsync(ct);
    }

    public Task UpdateAsync(JiraSource source, CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task<bool> DeleteAsync(WorkspaceId workspace, JiraSourceId id, CancellationToken ct)
    {
        var deleted = await db.JiraSources
            .Where(s => s.WorkspaceId == workspace && s.Id == id)
            .ExecuteDeleteAsync(ct);
        return deleted > 0;
    }
}
