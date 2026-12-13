using System.Text.RegularExpressions;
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
        string commitSha,
        CancellationToken ct)
    {
        if (!CommitShaPattern().IsMatch(commitSha))
        {
            return new(ServiceOutcome.Invalid, null, "commitSha must be a 40-character hexadecimal git commit id.");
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
            TargetCommitSha = commitSha.ToLowerInvariant(),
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
