using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodebaseIntelligence.Infrastructure.Ingestion;

internal sealed partial class IngestionService(AppDbContext db, TimeProvider time) : IIngestionService
{
    [GeneratedRegex("^[0-9a-fA-F]{40}$")]
    private static partial Regex CommitShaPattern();

    public async Task<ServiceResult<IngestionJobDto>> EnqueueAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? commitSha,
        CancellationToken ct)
    {
        // Empty means "latest". The API has no git mirror, so the worker resolves it after fetching.
        var target = string.IsNullOrWhiteSpace(commitSha) ? string.Empty : commitSha;
        if (target.Length > 0 && !CommitShaPattern().IsMatch(target))
        {
            return new(ServiceOutcome.Invalid, null, "commitSha must be empty or a 40-character hexadecimal git commit id.");
        }

        var repo = await db.Repositories.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == repository && r.WorkspaceId == workspace, ct);
        if (repo is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var active = await FindActiveJobAsync(workspace, repository, ct);
        if (active is not null)
        {
            return new(ServiceOutcome.Ok, ToDto(active), null);
        }

        var job = new IngestionJob
        {
            Id = IngestionJobId.New(),
            WorkspaceId = workspace,
            RepositoryId = repository,
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Queued,
            TargetCommitSha = target.ToLowerInvariant(),
            BaseCommitSha = repo.LastIndexedCommit,
            Attempts = 0,
            CreatedAt = time.GetUtcNow(),
            UpdatedAt = time.GetUtcNow(),
            Phase = IngestionPhase.None,
        };

        db.IngestionJobs.Add(job);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            var existing = await FindActiveJobAsync(workspace, repository, ct);
            if (existing is not null)
            {
                return new(ServiceOutcome.Ok, ToDto(existing), null);
            }

            throw;
        }

        return new(ServiceOutcome.Created, ToDto(job), null);
    }

    public async Task<ServiceResult<IngestionJobDto>> GetJobAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IngestionJobId job,
        CancellationToken ct)
    {
        var entity = await db.IngestionJobs.AsNoTracking()
            .SingleOrDefaultAsync(
                j => j.Id == job && j.WorkspaceId == workspace && j.RepositoryId == repository,
                ct);
        return entity is null
            ? new(ServiceOutcome.NotFound, null, null)
            : new(ServiceOutcome.Ok, ToDto(entity), null);
    }

    public async Task<ServiceResult<Page<IngestionJobDto>>> ListJobsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        PageRequest page,
        CancellationToken ct)
    {
        var repoExists = await db.Repositories.AsNoTracking()
            .AnyAsync(r => r.Id == repository && r.WorkspaceId == workspace, ct);
        if (!repoExists)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var (limit, warnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var fingerprint = $"ingestion-jobs:{repository.Value:N}";
        DateTimeOffset? anchorCreatedAt = null;
        Guid? afterId = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecode(page.Cursor, fingerprint, out var payload) || payload.EntityId is not { } cursorId)
            {
                return new(ServiceOutcome.Invalid, null, "cursor is not valid for this list.");
            }

            anchorCreatedAt = await db.IngestionJobs.AsNoTracking()
                .Where(j => j.Id == new IngestionJobId(cursorId)
                            && j.WorkspaceId == workspace
                            && j.RepositoryId == repository)
                .Select(j => (DateTimeOffset?)j.CreatedAt)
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
                 FROM ingestion_jobs
                 WHERE "WorkspaceId" = {workspace.Value}
                   AND "RepositoryId" = {repository.Value}
                   AND (CAST({anchorCreatedAt} AS timestamptz) IS NULL
                        OR "CreatedAt" < CAST({anchorCreatedAt} AS timestamptz)
                        OR ("CreatedAt" = CAST({anchorCreatedAt} AS timestamptz) AND "Id" < CAST({afterId} AS uuid)))
                 ORDER BY "CreatedAt" DESC, "Id" DESC
                 LIMIT {limit + 1}
                 """)
            .ToListAsync(ct);

        var hasMore = orderedIds.Count > limit;
        var pageIds = orderedIds.Take(limit).Select(id => new IngestionJobId(id)).ToList();
        var rows = await db.IngestionJobs.AsNoTracking()
            .Where(j => pageIds.Contains(j.Id) && j.WorkspaceId == workspace && j.RepositoryId == repository)
            .ToListAsync(ct);
        var byId = rows.ToDictionary(j => j.Id);
        var items = pageIds.Where(byId.ContainsKey).Select(id => ToDto(byId[id])).ToList();

        var nextCursor = hasMore
            ? PageCursor.Encode(new CursorPayload(null, null, null, null, pageIds[^1].Value), fingerprint)
            : null;
        return new(ServiceOutcome.Ok, new Page<IngestionJobDto>(items, nextCursor, false, warnings), null);
    }

    private Task<IngestionJob?> FindActiveJobAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
        db.IngestionJobs.AsNoTracking()
            .Where(j => j.WorkspaceId == workspace
                        && j.RepositoryId == repository
                        && (j.Status == IngestionJobStatus.Queued || j.Status == IngestionJobStatus.Running))
            .OrderByDescending(j => j.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private static IngestionJobDto ToDto(IngestionJob j) =>
        new(
            j.Id,
            j.RepositoryId,
            j.Status,
            j.Phase,
            j.TargetCommitSha,
            j.Attempts,
            j.NextAttemptAt,
            j.Error,
            j.CreatedAt,
            j.CompletedAt);
}
