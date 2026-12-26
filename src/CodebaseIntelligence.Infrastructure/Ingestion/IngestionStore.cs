using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CodebaseIntelligence.Infrastructure.Ingestion;

internal sealed class IngestionStore(AppDbContext db, TimeProvider time, ILogger<IngestionStore> logger) : IIngestionStore
{
    public async Task<ClaimedJob?> ClaimNextAsync(TimeSpan leaseTimeout, int maxAttempts, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var leaseCutoff = now - leaseTimeout;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Status == IngestionJobStatus.Running
                        && j.UpdatedAt < leaseCutoff
                        && j.Attempts >= maxAttempts)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Failed)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(j => j.Error, j => j.Error ?? "Lease expired after maximum attempts."),
                ct);

        var jobId = await db.Database
            .SqlQuery<Guid>(
                $"""
                 SELECT "Id" AS "Value"
                 FROM ingestion_jobs
                 WHERE ("Status" = 'Queued' AND ("NextAttemptAt" IS NULL OR "NextAttemptAt" <= {now}))
                    OR ("Status" = 'Running' AND "UpdatedAt" < {leaseCutoff} AND "Attempts" < {maxAttempts})
                 ORDER BY COALESCE("NextAttemptAt", "CreatedAt")
                 LIMIT 1
                 FOR UPDATE SKIP LOCKED
                 """)
            .FirstOrDefaultAsync(ct);

        if (jobId == Guid.Empty)
        {
            await tx.CommitAsync(ct);
            return null;
        }

        var ingestionJobId = new IngestionJobId(jobId);
        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == ingestionJobId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Running)
                    .SetProperty(j => j.Attempts, j => j.Attempts + 1)
                    .SetProperty(j => j.StartedAt, j => j.StartedAt ?? now)
                    .SetProperty(j => j.UpdatedAt, now)
                    .SetProperty(j => j.NextAttemptAt, (DateTimeOffset?)null),
                ct);
        var job = await db.IngestionJobs.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(j => j.Id == ingestionJobId, ct);

        var repo = await db.Repositories.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == job.RepositoryId, ct);

        await tx.CommitAsync(ct);

        return new ClaimedJob(
            job.Id,
            job.WorkspaceId,
            job.RepositoryId,
            repo.Location,
            job.TargetCommitSha,
            repo.LastIndexedCommit,
            job.KnowledgeVersionId,
            job.Checkpoint,
            job.Attempts,
            repo.DefaultBranch);
    }

    public async Task SetPhaseAsync(ClaimedJob job, IngestionPhase phase, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.Phase, phase).SetProperty(j => j.UpdatedAt, now),
                ct);
    }

    public async Task SetTargetCommitAsync(ClaimedJob job, string commitSha, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.TargetCommitSha, commitSha).SetProperty(j => j.UpdatedAt, now),
                ct);
    }

    public async Task CompleteNoOpAsync(ClaimedJob job, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Succeeded)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.UpdatedAt, now)
                    .SetProperty(j => j.Phase, IngestionPhase.None),
                ct);
    }

    public async Task<BuildingVersion> BeginVersionAsync(ClaimedJob job, CancellationToken ct)
    {
        var jobRow = await db.IngestionJobs.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId, ct);

        if (jobRow.KnowledgeVersionId is { } linkedId)
        {
            var linked = await db.KnowledgeVersions.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(v => v.Id == linkedId && v.WorkspaceId == job.WorkspaceId, ct);
            if (linked.Status == KnowledgeVersionStatus.Building)
            {
                return new BuildingVersion(linked.Id, linked.Number);
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var staleVersions = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(v => v.WorkspaceId == job.WorkspaceId
                        && v.RepositoryId == job.RepositoryId
                        && (v.Status == KnowledgeVersionStatus.Building || v.Status == KnowledgeVersionStatus.Failed))
            .OrderByDescending(v => v.Number)
            .ToListAsync(ct);

        foreach (var stale in staleVersions)
        {
            if (stale.PublishedAt is not null)
            {
                continue;
            }

            await db.Files.IgnoreQueryFilters()
                .Where(f => f.WorkspaceId == job.WorkspaceId
                            && f.RepositoryId == job.RepositoryId
                            && f.ValidFromVersion == stale.Number
                            && f.ValidToVersion == null)
                .ExecuteDeleteAsync(ct);

            if (stale.Status == KnowledgeVersionStatus.Building)
            {
                await db.Files.IgnoreQueryFilters()
                    .Where(f => f.WorkspaceId == job.WorkspaceId
                                && f.RepositoryId == job.RepositoryId
                                && f.ValidToVersion == stale.Number)
                    .ExecuteUpdateAsync(s => s.SetProperty(f => f.ValidToVersion, (int?)null), ct);
            }

            await db.KnowledgeVersions.IgnoreQueryFilters()
                .Where(v => v.Id == stale.Id && v.WorkspaceId == job.WorkspaceId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, KnowledgeVersionStatus.Failed), ct);
        }

        var maxNumber = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(v => v.WorkspaceId == job.WorkspaceId && v.RepositoryId == job.RepositoryId)
            .MaxAsync(v => (int?)v.Number, ct) ?? 0;

        var version = new KnowledgeVersion
        {
            Id = KnowledgeVersionId.New(),
            WorkspaceId = job.WorkspaceId,
            RepositoryId = job.RepositoryId,
            Number = maxNumber + 1,
            CommitSha = job.TargetCommitSha,
            Status = KnowledgeVersionStatus.Building,
            CreatedAt = time.GetUtcNow(),
        };

        db.KnowledgeVersions.Add(version);
        await db.SaveChangesAsync(ct);

        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.KnowledgeVersionId, version.Id),
                ct);
        await tx.CommitAsync(ct);

        return new BuildingVersion(version.Id, version.Number);
    }

    public async Task UpsertBatchAsync(
        ClaimedJob job,
        BuildingVersion version,
        IReadOnlyList<GitTreeEntry> batch,
        CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        try
        {
            var paths = batch.Select(b => b.Path).ToList();
            var currentByPath = await db.Files.IgnoreQueryFilters()
                .Where(f => f.WorkspaceId == job.WorkspaceId
                            && f.RepositoryId == job.RepositoryId
                            && f.ValidToVersion == null
                            && paths.Contains(f.Path))
                .ToDictionaryAsync(f => f.Path, ct);

            var toClose = new List<string>();
            var toInsert = new List<SourceFile>();

            foreach (var entry in batch)
            {
                if (currentByPath.TryGetValue(entry.Path, out var current))
                {
                    if (current.ValidFromVersion == version.Number)
                    {
                        continue;
                    }

                    // A row without stored content (ArtifactSha256 null) is re-written even when the blob is unchanged.
                    if (current.ContentHash == entry.BlobSha && current.ArtifactSha256 == entry.ArtifactSha256)
                    {
                        continue;
                    }

                    if (current.ValidFromVersion < version.Number)
                    {
                        toClose.Add(entry.Path);
                        toInsert.Add(NewFile(job, version, entry));
                    }
                }
                else
                {
                    toInsert.Add(NewFile(job, version, entry));
                }
            }

            if (toClose.Count > 0)
            {
                await db.Files.IgnoreQueryFilters()
                    .Where(f => f.WorkspaceId == job.WorkspaceId
                                && f.RepositoryId == job.RepositoryId
                                && f.ValidToVersion == null
                                && toClose.Contains(f.Path))
                    .ExecuteUpdateAsync(s => s.SetProperty(f => f.ValidToVersion, version.Number), ct);
            }

            if (toInsert.Count > 0)
            {
                db.Files.AddRange(toInsert);
                await db.SaveChangesAsync(ct);
            }

            var lastPath = batch[^1].Path;
            var now = time.GetUtcNow();
            await db.IngestionJobs.IgnoreQueryFilters()
                .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(j => j.Checkpoint, lastPath).SetProperty(j => j.UpdatedAt, now),
                    ct);

            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            throw new IngestionPermanentException("Unique constraint violation during file upsert.", ex);
        }
    }

    public async Task CloseMissingAsync(
        ClaimedJob job,
        BuildingVersion version,
        IReadOnlySet<string> presentPaths,
        CancellationToken ct)
    {
        await db.Files.IgnoreQueryFilters()
            .Where(f => f.WorkspaceId == job.WorkspaceId
                        && f.RepositoryId == job.RepositoryId
                        && f.ValidToVersion == null
                        && f.ValidFromVersion < version.Number
                        && !presentPaths.Contains(f.Path))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.ValidToVersion, version.Number), ct);
    }

    public async Task<bool> NeedsAnalysisAsync(ClaimedJob job, CancellationToken ct)
    {
        // Rows ingested before content was stored need a write pass even when no analysis is due.
        var missingContent = await db.Files.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(
                f => f.WorkspaceId == job.WorkspaceId
                     && f.RepositoryId == job.RepositoryId
                     && f.ValidToVersion == null
                     && f.ArtifactSha256 == null,
                ct);
        if (missingContent)
        {
            return true;
        }

        var hasAnalyzable = await db.Files.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(
                f => f.WorkspaceId == job.WorkspaceId
                     && f.RepositoryId == job.RepositoryId
                     && f.ValidToVersion == null
                     && (f.Language == SourceLanguage.CSharp || f.Language == SourceLanguage.TypeScript),
                ct);
        if (!hasAnalyzable)
        {
            return false;
        }

        return !await db.Symbols.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(
                s => s.WorkspaceId == job.WorkspaceId
                     && s.RepositoryId == job.RepositoryId
                     && s.ValidToVersion == null,
                ct);
    }

    public async Task PublishAsync(ClaimedJob job, BuildingVersion version, CodeExtractionResult extraction, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await PersistExtractionAsync(job, version, extraction, ct);

        await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(v => v.WorkspaceId == job.WorkspaceId
                        && v.RepositoryId == job.RepositoryId
                        && v.Status == KnowledgeVersionStatus.Published
                        && v.Id != version.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, KnowledgeVersionStatus.Failed), ct);

        var versionUpdated = await db.KnowledgeVersions.IgnoreQueryFilters()
            .Where(v => v.Id == version.Id
                        && v.WorkspaceId == job.WorkspaceId
                        && v.Status == KnowledgeVersionStatus.Building)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(v => v.Status, KnowledgeVersionStatus.Published)
                    .SetProperty(v => v.PublishedAt, now),
                ct);

        if (versionUpdated == 0)
        {
            throw new IngestionPermanentException("Knowledge version is not in Building state.");
        }

        var repoUpdated = await db.Repositories.IgnoreQueryFilters()
            .Where(r => r.Id == job.RepositoryId && r.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastIndexedCommit, job.TargetCommitSha), ct);

        if (repoUpdated == 0)
        {
            throw new IngestionPermanentException("Repository not found for publish.");
        }

        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Succeeded)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.UpdatedAt, now)
                    .SetProperty(j => j.Phase, IngestionPhase.None),
                ct);

        await tx.CommitAsync(ct);
    }

    public async Task RequeueAsync(ClaimedJob job, string errorMessage, DateTimeOffset nextAttemptAt, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Queued)
                    .SetProperty(j => j.Error, errorMessage)
                    .SetProperty(j => j.NextAttemptAt, nextAttemptAt)
                    .SetProperty(j => j.UpdatedAt, now),
                ct);
    }

    public async Task FailAsync(ClaimedJob job, BuildingVersion? version, string errorMessage, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await db.IngestionJobs.IgnoreQueryFilters()
            .Where(j => j.Id == job.JobId && j.WorkspaceId == job.WorkspaceId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.Status, IngestionJobStatus.Failed)
                    .SetProperty(j => j.Error, errorMessage)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(j => j.UpdatedAt, now),
                ct);

        if (version is not null)
        {
            await db.KnowledgeVersions.IgnoreQueryFilters()
                .Where(v => v.Id == version.Id
                            && v.WorkspaceId == job.WorkspaceId
                            && v.Status == KnowledgeVersionStatus.Building)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, KnowledgeVersionStatus.Failed), ct);
        }

        await tx.CommitAsync(ct);
    }

    private async Task PersistExtractionAsync(ClaimedJob job, BuildingVersion version, CodeExtractionResult extraction, CancellationToken ct)
    {
        db.ChangeTracker.Clear();

        var pathToFile = await db.Files.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.WorkspaceId == job.WorkspaceId
                        && f.RepositoryId == job.RepositoryId
                        && f.ValidToVersion == null)
            .ToDictionaryAsync(f => f.Path, f => f.Id, ct);

        var extractedSymbolIds = extraction.Symbols.Select(s => s.Id).ToHashSet();
        var skippedSymbols = 0;

        foreach (var sym in extraction.Symbols.OrderBy(s => s.Id.Value))
        {
            if (!pathToFile.TryGetValue(sym.Evidence.Path, out var fileId))
            {
                skippedSymbols++;
                continue;
            }

            var evidence = new SourceEvidence(
                fileId,
                sym.Evidence.CommitSha,
                sym.Evidence.StartLine,
                sym.Evidence.EndLine);

            var exists = await db.Symbols.IgnoreQueryFilters().AsNoTracking().AnyAsync(s => s.Id == sym.Id, ct);
            if (exists)
            {
                await db.Symbols.IgnoreQueryFilters()
                    .Where(s => s.Id == sym.Id)
                    .ExecuteUpdateAsync(
                        s => s
                            .SetProperty(x => x.Name, sym.Name)
                            .SetProperty(x => x.QualifiedName, sym.QualifiedName)
                            .SetProperty(x => x.Kind, sym.Kind)
                            .SetProperty(x => x.Language, sym.Language)
                            .SetProperty(x => x.ParentId, sym.ParentId)
                            .SetProperty(x => x.Signature, sym.Signature)
                            .SetProperty(x => x.Accessibility, sym.Accessibility)
                            .SetProperty(x => x.Evidence, evidence)
                            .SetProperty(x => x.ExtractionMethod, sym.ExtractionMethod)
                            .SetProperty(x => x.AnalyzerVersion, sym.AnalyzerVersion)
                            .SetProperty(x => x.ValidFromVersion, version.Number)
                            .SetProperty(x => x.ValidToVersion, (int?)null)
                            .SetProperty(x => x.FileId, fileId),
                        ct);
            }
            else
            {
                db.Symbols.Add(new Symbol
                {
                    Id = sym.Id,
                    WorkspaceId = job.WorkspaceId,
                    RepositoryId = job.RepositoryId,
                    FileId = fileId,
                    Key = sym.Key,
                    Name = sym.Name,
                    QualifiedName = sym.QualifiedName,
                    Kind = sym.Kind,
                    Language = sym.Language,
                    ParentId = sym.ParentId,
                    Signature = sym.Signature,
                    Accessibility = sym.Accessibility,
                    Evidence = evidence,
                    ExtractionMethod = sym.ExtractionMethod,
                    AnalyzerVersion = sym.AnalyzerVersion,
                    ValidFromVersion = version.Number,
                    ValidToVersion = null,
                });
            }
        }

        await db.SaveChangesAsync(ct);

        await db.Symbols.IgnoreQueryFilters()
            .Where(s => s.WorkspaceId == job.WorkspaceId
                        && s.RepositoryId == job.RepositoryId
                        && s.ValidToVersion == null
                        && !extractedSymbolIds.Contains(s.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ValidToVersion, version.Number), ct);

        if (skippedSymbols > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Skipped {SkippedSymbols} symbols without a current file row for repository {RepositoryId}",
                skippedSymbols,
                job.RepositoryId);
        }

        var extractedRelIds = extraction.Relationships.Select(r => r.Id).ToHashSet();
        var skippedRels = 0;
        foreach (var rel in extraction.Relationships.OrderBy(r => r.Id.Value))
        {
            if (!pathToFile.TryGetValue(rel.Evidence.Path, out var fileId))
            {
                skippedRels++;
                continue;
            }

            var evidence = new SourceEvidence(fileId, rel.Evidence.CommitSha, rel.Evidence.StartLine, rel.Evidence.EndLine);
            var exists = await db.Relationships.IgnoreQueryFilters().AsNoTracking().AnyAsync(r => r.Id == rel.Id, ct);
            if (exists)
            {
                await db.Relationships.IgnoreQueryFilters()
                    .Where(r => r.Id == rel.Id)
                    .ExecuteUpdateAsync(
                        r => r
                            .SetProperty(x => x.Type, rel.Type)
                            .SetProperty(x => x.TargetKind, rel.TargetSymbolId is null ? null : EntityKind.Symbol)
                            .SetProperty(x => x.TargetId, rel.TargetSymbolId?.Value)
                            .SetProperty(x => x.TargetExternalKey, rel.TargetExternalKey)
                            .SetProperty(x => x.Origin, rel.Origin)
                            .SetProperty(x => x.Confidence, rel.Confidence)
                            .SetProperty(x => x.Evidence, evidence)
                            .SetProperty(x => x.ExtractionMethod, rel.ExtractionMethod)
                            .SetProperty(x => x.AnalyzerVersion, rel.AnalyzerVersion)
                            .SetProperty(x => x.ValidFromVersion, version.Number)
                            .SetProperty(x => x.ValidToVersion, (int?)null),
                        ct);
            }
            else
            {
                db.Relationships.Add(new Relationship
                {
                    Id = rel.Id,
                    WorkspaceId = job.WorkspaceId,
                    RepositoryId = job.RepositoryId,
                    SourceKind = EntityKind.Symbol,
                    SourceId = rel.SourceId.Value,
                    Type = rel.Type,
                    TargetKind = rel.TargetSymbolId is null ? null : EntityKind.Symbol,
                    TargetId = rel.TargetSymbolId?.Value,
                    TargetExternalKey = rel.TargetExternalKey,
                    Origin = rel.Origin,
                    Confidence = rel.Confidence,
                    Evidence = evidence,
                    ExtractionMethod = rel.ExtractionMethod,
                    AnalyzerVersion = rel.AnalyzerVersion,
                    ValidFromVersion = version.Number,
                    ValidToVersion = null,
                });
            }
        }

        await db.SaveChangesAsync(ct);

        await db.Relationships.IgnoreQueryFilters()
            .Where(r => r.WorkspaceId == job.WorkspaceId
                        && r.RepositoryId == job.RepositoryId
                        && r.ValidToVersion == null
                        && r.Origin != Origin.SourceLink
                        && r.Origin != Origin.Candidate
                        && !extractedRelIds.Contains(r.Id))
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.ValidToVersion, version.Number), ct);

        if (skippedRels > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Skipped {SkippedRelationships} relationships without a current file row for repository {RepositoryId}",
                skippedRels,
                job.RepositoryId);
        }
    }

    private static SourceFile NewFile(ClaimedJob job, BuildingVersion version, GitTreeEntry entry) =>
        new()
        {
            Id = FileId.For(job.RepositoryId, entry.Path, version.Number),
            WorkspaceId = job.WorkspaceId,
            RepositoryId = job.RepositoryId,
            Path = entry.Path,
            Language = SourceLanguageResolver.FromPath(entry.Path),
            ContentHash = entry.BlobSha,
            ArtifactSha256 = entry.ArtifactSha256,
            SizeBytes = entry.SizeBytes,
            CommitSha = job.TargetCommitSha,
            ValidFromVersion = version.Number,
            ValidToVersion = null,
        };
}
