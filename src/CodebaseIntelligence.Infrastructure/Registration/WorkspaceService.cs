using CodebaseIntelligence.Application.Abstractions.Query;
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

    public async Task<ServiceResult<Page<WorkspaceDto>>> ListAsync(PageRequest page, CancellationToken ct)
    {
        var (limit, warnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        const string fingerprint = "workspaces";
        DateTimeOffset? anchorCreatedAt = null;
        Guid? afterId = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecode(page.Cursor, fingerprint, out var payload) || payload.EntityId is not { } cursorId)
            {
                return new(ServiceOutcome.Invalid, null, "cursor is not valid for this list.");
            }

            anchorCreatedAt = await db.Workspaces.AsNoTracking()
                .Where(w => w.Id == new WorkspaceId(cursorId))
                .Select(w => (DateTimeOffset?)w.CreatedAt)
                .SingleOrDefaultAsync(ct);
            if (anchorCreatedAt is null)
            {
                return new(ServiceOutcome.Invalid, null, "cursor is not valid for this list.");
            }

            afterId = cursorId;
        }

        // Keyset order is decided in SQL: EF cannot translate the strongly typed id's Value for ordering, and
        // both the ordering and the seek must use the same Postgres uuid ordering.
        var orderedIds = await db.Database
            .SqlQuery<Guid>(
                $"""
                 SELECT "Id" AS "Value"
                 FROM workspaces
                 WHERE (CAST({anchorCreatedAt} AS timestamptz) IS NULL
                        OR "CreatedAt" < CAST({anchorCreatedAt} AS timestamptz)
                        OR ("CreatedAt" = CAST({anchorCreatedAt} AS timestamptz) AND "Id" < CAST({afterId} AS uuid)))
                 ORDER BY "CreatedAt" DESC, "Id" DESC
                 LIMIT {limit + 1}
                 """)
            .ToListAsync(ct);

        var hasMore = orderedIds.Count > limit;
        var pageIds = orderedIds.Take(limit).Select(id => new WorkspaceId(id)).ToList();
        var rows = await db.Workspaces.AsNoTracking().Where(w => pageIds.Contains(w.Id)).ToListAsync(ct);
        var byId = rows.ToDictionary(w => w.Id);
        var items = pageIds.Where(byId.ContainsKey).Select(id => ToDto(byId[id])).ToList();

        var nextCursor = hasMore
            ? PageCursor.Encode(new CursorPayload(null, null, null, null, pageIds[^1].Value), fingerprint)
            : null;
        return new(ServiceOutcome.Ok, new Page<WorkspaceDto>(items, nextCursor, false, warnings), null);
    }

    private static WorkspaceDto ToDto(Workspace w) => new(w.Id, w.Name, w.CreatedAt);
}
