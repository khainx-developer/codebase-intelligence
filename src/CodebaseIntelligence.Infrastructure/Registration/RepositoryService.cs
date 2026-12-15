using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CodebaseIntelligence.Infrastructure.Registration;

internal sealed class RepositoryService(
    AppDbContext db,
    TimeProvider time,
    IOptions<RegistrationOptions> registration) : IRepositoryService
{
    public const string RepositoryListCapWarning = "repository list was truncated at the maximum of 200.";

    private const int ListCap = 200;
    public async Task<ServiceResult<RepositoryDto>> RegisterAsync(
        WorkspaceId workspace,
        string name,
        string location,
        string defaultBranch,
        CancellationToken ct)
    {
        var workspaceExists = await db.Workspaces.AnyAsync(w => w.Id == workspace, ct);
        if (!workspaceExists)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return new(ServiceOutcome.Invalid, null, "Name is required.");
        }

        if (string.IsNullOrWhiteSpace(defaultBranch))
        {
            return new(ServiceOutcome.Invalid, null, "Default branch is required.");
        }

        var locationError = RepositoryLocationValidator.Validate(location, registration.Value.AllowedLocalRoots);
        if (locationError is not null)
        {
            return new(ServiceOutcome.Invalid, null, locationError);
        }

        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspace,
            Name = name.Trim(),
            Location = location.Trim(),
            DefaultBranch = defaultBranch.Trim(),
            CreatedAt = time.GetUtcNow(),
        };

        db.Repositories.Add(repo);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return new(ServiceOutcome.Conflict, null, "A repository with this name already exists in the workspace.");
        }

        return new(ServiceOutcome.Created, ToDto(repo), null);
    }

    public async Task<ServiceResult<RepositoryDto>> GetAsync(WorkspaceId workspace, RepositoryId id, CancellationToken ct)
    {
        var repo = await db.Repositories.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id && r.WorkspaceId == workspace, ct);
        return repo is null
            ? new(ServiceOutcome.NotFound, null, null)
            : new(ServiceOutcome.Ok, ToDto(repo), null);
    }

    public async Task<ServiceResult<Page<RepositorySummaryDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct)
    {
        var rows = await db.Repositories.AsNoTracking()
            .Where(r => r.WorkspaceId == workspace)
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .Take(ListCap + 1)
            .ToListAsync(ct);

        var truncated = rows.Count > ListCap;
        var items = rows.Take(ListCap).Select(ToSummaryDto).ToList();
        IReadOnlyList<string> warnings = truncated ? [RepositoryListCapWarning] : [];
        return new(ServiceOutcome.Ok, new Page<RepositorySummaryDto>(items, null, truncated, warnings), null);
    }

    private static RepositoryDto ToDto(Repository r) =>
        new(r.Id, r.WorkspaceId, r.Name, r.Location, r.DefaultBranch, r.LastIndexedCommit, r.CreatedAt);

    private static RepositorySummaryDto ToSummaryDto(Repository r) =>
        new(r.Id, r.Name, r.DefaultBranch, r.LastIndexedCommit);
}
