using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.GitHub;

internal sealed class GitHubSourceStore(AppDbContext db) : IGitHubSourceStore
{
    public async Task<IReadOnlyList<GitHubSource>> ListAsync(WorkspaceId workspace, CancellationToken ct) =>
        await db.GitHubSources.AsNoTracking()
            .Where(s => s.WorkspaceId == workspace)
            .OrderBy(s => s.Owner).ThenBy(s => s.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<GitHubSource>> ListEnabledAsync(CancellationToken ct) =>
        await db.GitHubSources.AsNoTracking()
            .Where(s => s.Enabled)
            .OrderBy(s => s.WorkspaceId).ThenBy(s => s.RepositoryId)
            .ToListAsync(ct);

    public async Task<GitHubSource?> GetAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct) =>
        await db.GitHubSources.FirstOrDefaultAsync(s => s.WorkspaceId == workspace && s.Id == id, ct);

    public Task<bool> RepositoryHasSourceAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        db.GitHubSources.AnyAsync(s => s.WorkspaceId == workspace && s.RepositoryId == repository, ct);

    public Task<bool> RepositoryExistsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        db.Repositories.AnyAsync(r => r.WorkspaceId == workspace && r.Id == repository, ct);

    public async Task AddAsync(GitHubSource source, CancellationToken ct)
    {
        db.GitHubSources.Add(source);
        await db.SaveChangesAsync(ct);
    }

    public Task UpdateAsync(GitHubSource source, CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task<bool> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct)
    {
        var deleted = await db.GitHubSources
            .Where(s => s.WorkspaceId == workspace && s.Id == id)
            .ExecuteDeleteAsync(ct);
        return deleted > 0;
    }
}
