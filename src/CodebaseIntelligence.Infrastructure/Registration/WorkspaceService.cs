using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodebaseIntelligence.Infrastructure.Registration;

internal sealed class WorkspaceService(AppDbContext db, TimeProvider time) : IWorkspaceService
{
    public async Task<ServiceResult<WorkspaceDto>> CreateAsync(string name, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new(ServiceOutcome.Invalid, null, "Name is required.");
        }

        var workspace = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = name.Trim(),
            CreatedAt = time.GetUtcNow(),
        };

        db.Workspaces.Add(workspace);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            return new(ServiceOutcome.Conflict, null, "A workspace with this name already exists.");
        }

        return new(ServiceOutcome.Created, ToDto(workspace), null);
    }

    public async Task<ServiceResult<WorkspaceDto>> GetAsync(WorkspaceId id, CancellationToken ct)
    {
        var workspace = await db.Workspaces.AsNoTracking().SingleOrDefaultAsync(w => w.Id == id, ct);
        return workspace is null
            ? new(ServiceOutcome.NotFound, null, null)
            : new(ServiceOutcome.Ok, ToDto(workspace), null);
    }

    private static WorkspaceDto ToDto(Workspace w) => new(w.Id, w.Name, w.CreatedAt);
}
