using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests;

[Collection(IngestionPipelineTestSequence.Name)]
public sealed class IngestionPipelineTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Happy_path_publishes_files_and_advances_last_indexed_commit()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        fixture.Write("src/b.cs", "class B {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);

        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        Assert.NotNull(claimed);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Succeeded, job.Status);

        var files = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repositoryId).ToListAsync(Ct);
        Assert.Equal(2, files.Count);
        Assert.All(files, f => Assert.Null(f.ValidToVersion));
        Assert.All(files, f => Assert.Equal(1, f.ValidFromVersion));
        Assert.All(files, f => Assert.Equal(sha, f.CommitSha));
        Assert.All(files, f => Assert.Equal(FileId.For(repositoryId, f.Path, 1), f.Id));

        var version = await host.Db.KnowledgeVersions.AsNoTracking().SingleAsync(v => v.RepositoryId == repositoryId, Ct);
        Assert.Equal(KnowledgeVersionStatus.Published, version.Status);

        var repo = await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct);
        Assert.Equal(sha, repo.LastIndexedCommit);
    }

    [Fact]
    public async Task Empty_target_ingests_latest_commit_of_default_branch()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        fixture.Commit("c1");
        fixture.Write("src/b.cs", "class B {}");
        var head = fixture.Commit("c2");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);

        await RunToSuccessAsync(host, workspaceId, repositoryId, string.Empty);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.RepositoryId == repositoryId, Ct);
        Assert.Equal(IngestionJobStatus.Succeeded, job.Status);
        Assert.Equal(head, job.TargetCommitSha);
        var repo = await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct);
        Assert.Equal(head, repo.LastIndexedCommit);
    }

    [Fact]
    public async Task Second_run_for_same_commit_is_no_op()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write(
            "App.csproj",
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);

        await RunToSuccessAsync(host, workspaceId, repositoryId, sha);
        Assert.True(await host.Db.Symbols.AnyAsync(s => s.RepositoryId == repositoryId && s.ValidToVersion == null, Ct));

        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        Assert.Equal(1, await host.Db.KnowledgeVersions.CountAsync(v => v.RepositoryId == repositoryId, Ct));
        Assert.Equal(
            IngestionJobStatus.Succeeded,
            (await host.Db.IngestionJobs.AsNoTracking().OrderByDescending(j => j.CreatedAt).FirstAsync(Ct)).Status);
    }

    [Fact]
    public async Task Retry_after_publish_failure_reuses_version_and_succeeds()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        host.FaultStore.ThrowTransientOnPublish = true;
        await host.Pipeline.RunAsync(claimed!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Queued, job.Status);
        Assert.Equal(1, await host.Db.KnowledgeVersions.CountAsync(v => v.RepositoryId == repositoryId, Ct));

        host.FaultStore.ThrowTransientOnPublish = false;
        claimed = await WaitForClaimAsync(host.Store, ct: Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var files = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repositoryId).ToListAsync(Ct);
        Assert.Single(files);
        Assert.Equal(FileId.For(repositoryId, "src/a.cs", 1), files[0].Id);
        Assert.Equal(
            KnowledgeVersionStatus.Published,
            (await host.Db.KnowledgeVersions.AsNoTracking().SingleAsync(v => v.RepositoryId == repositoryId, Ct)).Status);
    }

    [Fact]
    public async Task Incremental_ingest_closes_modified_and_deleted_paths()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "a1");
        fixture.Write("src/b.cs", "b1");
        fixture.Write("src/c.cs", "c1");
        var sha1 = fixture.Commit("c1");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha1);

        fixture.Write("src/a.cs", "a2");
        fixture.Delete("src/b.cs");
        fixture.Write("src/d.cs", "d1");
        var sha2 = fixture.Commit("c2");

        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha2);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var files = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repositoryId).OrderBy(f => f.Path).ThenBy(f => f.ValidFromVersion).ToListAsync(Ct);
        var aRows = files.Where(f => f.Path == "src/a.cs").ToList();
        Assert.Equal(2, aRows.Count);
        Assert.Equal(1, aRows[0].ValidFromVersion);
        Assert.Equal(2, aRows[0].ValidToVersion);
        Assert.Equal(2, aRows[1].ValidFromVersion);
        Assert.Null(aRows[1].ValidToVersion);
        Assert.NotEqual(aRows[0].Id, aRows[1].Id);

        var b = files.Single(f => f.Path == "src/b.cs");
        Assert.Equal(2, b.ValidToVersion);

        var d = files.Single(f => f.Path == "src/d.cs");
        Assert.Null(d.ValidToVersion);
        Assert.Equal(2, d.ValidFromVersion);

        var c = files.Single(f => f.Path == "src/c.cs");
        Assert.Equal(1, c.ValidFromVersion);
        Assert.Null(c.ValidToVersion);
    }

    [Fact]
    public async Task Delete_and_readd_creates_new_file_id_span()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "v1");
        var sha1 = fixture.Commit("c1");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha1);

        fixture.Delete("src/a.cs");
        var sha2 = fixture.Commit("c2");
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha2);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct))!, Ct);

        fixture.Write("src/a.cs", "v3");
        var sha3 = fixture.Commit("c3");
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha3);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct))!, Ct);

        var aRows = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repositoryId && f.Path == "src/a.cs").ToListAsync(Ct);
        Assert.Equal(2, aRows.Count);
        var closed = aRows.Single(r => r.ValidToVersion is not null);
        var current = aRows.Single(r => r.ValidToVersion is null);
        Assert.Equal(FileId.For(repositoryId, "src/a.cs", 1), closed.Id);
        Assert.Equal(FileId.For(repositoryId, "src/a.cs", 3), current.Id);
    }

    [Fact]
    public async Task Partial_unique_index_rejects_two_current_rows_for_same_path()
    {
        var workspaceEntity = new Workspace { Id = WorkspaceId.New(), Name = "w-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspaceEntity.Id,
            Name = "r",
            Location = "https://example.invalid/r.git",
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await using var db = postgres.CreateContext();
        db.Add(workspaceEntity);
        db.Add(repo);
        await db.SaveChangesAsync(Ct);

        var path = "src/a.cs";
        db.Files.Add(CurrentFile(repo, path, 1, 'a'));
        db.Files.Add(CurrentFile(repo, path, 2, 'b'));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        Assert.Equal("UX_files_RepositoryId_Path_current", (ex.InnerException as Npgsql.PostgresException)?.ConstraintName);
    }

    [Fact]
    public async Task Closed_and_current_rows_for_same_path_are_allowed()
    {
        var workspaceEntity = new Workspace { Id = WorkspaceId.New(), Name = "w-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspaceEntity.Id,
            Name = "r",
            Location = "https://example.invalid/r.git",
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await using var db = postgres.CreateContext();
        db.Add(workspaceEntity);
        db.Add(repo);
        var path = "src/a.cs";
        var closed = CurrentFile(repo, path, 1, 'a');
        closed.ValidToVersion = 2;
        db.Files.Add(closed);
        db.Files.Add(CurrentFile(repo, path, 2, 'b'));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Resume_skips_checkpointed_paths()
    {
        using var fixture = new Support.GitFixtureRepo();
        for (var i = 1; i <= 5; i++)
        {
            fixture.Write($"src/f{i:D2}.cs", $"class F{i} {{}}");
        }

        var sha = fixture.Commit("five");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            batchSize: 2);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        host.FaultStore.CancelAfterUpsertBatchNumber = 2;
        await Assert.ThrowsAsync<OperationCanceledException>(() => host.Pipeline.RunAsync(claimed!, Ct));

        var paused = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Running, paused.Status);
        Assert.Equal("src/f04.cs", paused.Checkpoint);

        await host.Db.IngestionJobs
            .Where(j => j.Id == claimed!.JobId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-1)), Ct);

        var resumed = await host.Store.ClaimNextAsync(TimeSpan.Zero, 3, Ct);
        Assert.NotNull(resumed);
        host.FaultStore.CancelAfterUpsertBatchNumber = null;
        var upsertsBeforeFinish = host.FaultStore.UpsertBatchCallCount;
        await host.Pipeline.RunAsync(resumed!, Ct);

        Assert.Equal(2, upsertsBeforeFinish);
        Assert.Equal(3, host.FaultStore.UpsertBatchCallCount);

        var actual = await host.Db.Files.AsNoTracking().Where(f => f.RepositoryId == repositoryId).OrderBy(f => f.Path).ToListAsync(Ct);
        Assert.Equal(5, actual.Count);
        Assert.All(actual, f => Assert.Equal(1, f.ValidFromVersion));
        Assert.All(actual, f => Assert.Null(f.ValidToVersion));
        Assert.Equal(IngestionJobStatus.Succeeded, (await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct)).Status);
    }

    [Fact]
    public async Task Transient_errors_requeue_until_max_attempts()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        host.Git.TransientException = new IOException("transient git");
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var claimed = await WaitForClaimAsync(host.Store, ct: Ct);
            Assert.Equal(attempt, claimed!.Attempts);
            await host.Pipeline.RunAsync(claimed, Ct);
            var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed.JobId, Ct);
            if (attempt < 3)
            {
                Assert.Equal(IngestionJobStatus.Queued, job.Status);
                Assert.NotNull(job.NextAttemptAt);
            }
            else
            {
                Assert.Equal(IngestionJobStatus.Failed, job.Status);
                Assert.Null(job.NextAttemptAt);
            }
        }

        Assert.Null((await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct)).LastIndexedCommit);
        Assert.False(await host.Db.KnowledgeVersions.AnyAsync(
            v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Published,
            Ct));
    }

    [Fact]
    public async Task Claim_honours_next_attempt_at()
    {
        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        var ws = await SeedWorkspaceOnlyAsync(host.Db);
        var repo = await SeedRepositoryEntityAsync(host.Db, ws, Path.GetTempPath());

        var jobId = IngestionJobId.New();
        var future = DateTimeOffset.UtcNow.AddHours(1);
        host.Db.IngestionJobs.Add(new IngestionJob
        {
            Id = jobId,
            WorkspaceId = ws,
            RepositoryId = repo,
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Queued,
            TargetCommitSha = new string('a', 40),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            NextAttemptAt = future,
        });
        await host.Db.SaveChangesAsync(Ct);

        Assert.Null(await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct));

        await host.Db.IngestionJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct);

        Assert.NotNull(await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct));
    }

    [Fact]
    public async Task Unique_violation_on_batch_insert_fails_permanently()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        host.FaultStore.ThrowPermanentOnUpsert = true;
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Failed, job.Status);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public async Task Failed_run_leaves_no_published_version()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            maxAttempts: 1);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        host.FaultStore.ThrowTransientOnUpsert = true;
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        Assert.False(await host.Db.KnowledgeVersions.AnyAsync(v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Published, Ct));
        Assert.Null((await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct)).LastIndexedCommit);
    }

    [Fact]
    public async Task Publish_is_atomic_when_repository_update_fails()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            dbInterceptor: new Support.RepositoryUpdateFaultInterceptor());
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var version = await host.Db.KnowledgeVersions.AsNoTracking().SingleAsync(v => v.RepositoryId == repositoryId, Ct);
        Assert.Equal(KnowledgeVersionStatus.Building, version.Status);
        Assert.Null((await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct)).LastIndexedCommit);
        Assert.NotEqual(IngestionJobStatus.Succeeded, (await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct)).Status);
    }

    [Fact]
    public async Task Only_one_active_job_per_repository()
    {
        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        var ws = await SeedWorkspaceOnlyAsync(host.Db);
        var repoId = await SeedRepositoryEntityAsync(host.Db, ws, "https://example.invalid/r.git");

        host.Db.IngestionJobs.Add(NewQueuedJob(ws, repoId, new string('a', 40)));
        await host.Db.SaveChangesAsync(Ct);

        host.Db.IngestionJobs.Add(NewQueuedJob(ws, repoId, new string('b', 40)));
        await Assert.ThrowsAsync<DbUpdateException>(() => host.Db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Permanent_error_fails_on_first_attempt()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "x");
        var sha = fixture.Commit("c");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        host.Git.PermanentExceptionOnResolve = new IngestionPermanentException("bad ref");
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Failed, job.Status);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public async Task Unique_violation_from_store_on_batch_insert_fails_permanently()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            dbInterceptor: new Support.FileInsertUniqueViolationInterceptor());
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed!.JobId, Ct);
        Assert.Equal(IngestionJobStatus.Failed, job.Status);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public async Task Failed_publish_leaves_no_published_version()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("init");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            maxAttempts: 1);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);

        host.FaultStore.ThrowTransientOnPublish = true;
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);

        Assert.False(await host.Db.KnowledgeVersions.AnyAsync(
            v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Published,
            Ct));
        Assert.Null((await host.Db.Repositories.AsNoTracking().SingleAsync(r => r.Id == repositoryId, Ct)).LastIndexedCommit);
    }

    [Fact]
    public async Task Failed_version_cleanup_before_fresh_run_on_same_commit()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "v1");
        var sha1 = fixture.Commit("c1");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            maxAttempts: 1);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha1);

        fixture.Write("src/a.cs", "v2");
        var sha2 = fixture.Commit("c2");
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha2);
        host.FaultStore.ThrowTransientOnPublish = true;
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct))!, Ct);

        var failedVersion = await host.Db.KnowledgeVersions.AsNoTracking()
            .SingleAsync(v => v.RepositoryId == repositoryId && v.Number == 2, Ct);
        Assert.Equal(KnowledgeVersionStatus.Failed, failedVersion.Status);

        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha2);
        host.FaultStore.ThrowTransientOnPublish = false;
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct))!, Ct);

        Assert.False(await host.Db.Files.AnyAsync(f => f.RepositoryId == repositoryId && f.ValidFromVersion == 2, Ct));
        var aRows = await host.Db.Files.AsNoTracking()
            .Where(f => f.RepositoryId == repositoryId && f.Path == "src/a.cs")
            .OrderBy(f => f.ValidFromVersion)
            .ToListAsync(Ct);
        Assert.Equal(2, aRows.Count);
        Assert.Equal(1, aRows[0].ValidFromVersion);
        Assert.Equal(3, aRows[0].ValidToVersion);
        Assert.Equal(3, aRows[1].ValidFromVersion);
        Assert.Null(aRows[1].ValidToVersion);
        Assert.Equal(KnowledgeVersionStatus.Published, (await host.Db.KnowledgeVersions.AsNoTracking()
            .SingleAsync(v => v.RepositoryId == repositoryId && v.Number == 3, Ct)).Status);
    }

    [Fact]
    public async Task Stacked_failed_versions_clean_highest_first()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "v1");
        var sha1 = fixture.Commit("c1");

        await using var host = Support.IngestionTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            maxAttempts: 1);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha1);

        host.FaultStore.ThrowTransientOnPublish = true;

        fixture.Write("src/a.cs", "v2");
        var sha2 = fixture.Commit("c2");
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha2);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct))!, Ct);

        fixture.Write("src/a.cs", "v3");
        var sha3 = fixture.Commit("c3");
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha3);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 1, Ct))!, Ct);

        Assert.Equal(2, await host.Db.KnowledgeVersions.CountAsync(
            v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Failed,
            Ct));

        host.FaultStore.ThrowTransientOnPublish = false;
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha3);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct))!, Ct);

        Assert.False(await host.Db.Files.AnyAsync(
            f => f.RepositoryId == repositoryId && (f.ValidFromVersion == 2 || f.ValidFromVersion == 3),
            Ct));
        Assert.Single(await host.Db.Files.AsNoTracking()
            .Where(f => f.RepositoryId == repositoryId && f.Path == "src/a.cs" && f.ValidToVersion == null)
            .ToListAsync(Ct));
        Assert.Equal(4, (await host.Db.KnowledgeVersions.AsNoTracking()
            .SingleAsync(v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Published, Ct)).Number);
    }

    [Fact]
    public async Task Reingest_earlier_commit_after_delete_and_readd_does_not_collide()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "v1");
        var sha1 = fixture.Commit("c1");

        await using var host = Support.IngestionTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (workspaceId, repositoryId) = await SeedRepositoryAsync(host, fixture.Path);
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha1);

        fixture.Delete("src/a.cs");
        fixture.Commit("c2");
        fixture.Write("src/a.cs", "v3");
        var sha3 = fixture.Commit("c3");
        await RunToSuccessAsync(host, workspaceId, repositoryId, sha3);

        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha1);
        await host.Pipeline.RunAsync((await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct))!, Ct);

        var job = await host.Db.IngestionJobs.AsNoTracking().OrderByDescending(j => j.CreatedAt).FirstAsync(Ct);
        Assert.Equal(IngestionJobStatus.Succeeded, job.Status);

        var rows = await host.Db.Files.AsNoTracking()
            .Where(f => f.RepositoryId == repositoryId && f.Path == "src/a.cs")
            .ToListAsync(Ct);
        Assert.True(rows.Count >= 2);
        Assert.Single(rows, r => r.ValidToVersion == null);
    }

    [Fact]
    public async Task Concurrent_claim_returns_job_to_exactly_one_caller()
    {
        await using var hostA = Support.IngestionTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        await using var hostB = Support.IngestionTestServices.Create(postgres.ConnectionString, Path.GetTempPath());
        var ws = await SeedWorkspaceOnlyAsync(hostA.Db);
        var repoId = await SeedRepositoryEntityAsync(hostA.Db, ws, "https://example.invalid/r.git");
        hostA.Db.IngestionJobs.Add(NewQueuedJob(ws, repoId, new string('c', 40)));
        await hostA.Db.SaveChangesAsync(Ct);

        var results = await Task.WhenAll(
            hostA.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct),
            hostB.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct));
        Assert.Equal(1, results.Count(r => r is not null));
    }

    [Fact]
    public async Task Ingestion_is_scoped_per_workspace()
    {
        using var fixtureA = new Support.GitFixtureRepo();
        fixtureA.Write("src/a.cs", "a");
        var shaA = fixtureA.Commit("a");

        using var fixtureB = new Support.GitFixtureRepo();
        fixtureB.Write("src/b.cs", "b");
        var shaB = fixtureB.Commit("b");

        await using var hostA = Support.IngestionTestServices.Create(postgres.ConnectionString, fixtureA.Path);
        await using var hostB = Support.IngestionTestServices.Create(postgres.ConnectionString, fixtureB.Path);

        var (wsA, repoA) = await SeedRepositoryAsync(hostA, fixtureA.Path);
        var (wsB, repoB) = await SeedRepositoryAsync(hostB, fixtureB.Path);

        await RunToSuccessAsync(hostA, wsA, repoA, shaA);
        await RunToSuccessAsync(hostB, wsB, repoB, shaB);

        Assert.Equal(1, await hostA.Db.Files.CountAsync(f => f.WorkspaceId == wsA, Ct));
        Assert.Equal(0, await hostA.Db.Files.CountAsync(f => f.WorkspaceId == wsB, Ct));
        Assert.Equal(1, await hostB.Db.Files.CountAsync(f => f.WorkspaceId == wsB, Ct));
        Assert.Equal(0, await hostB.Db.Files.CountAsync(f => f.WorkspaceId == wsA, Ct));
    }

    private static SourceFile CurrentFile(Repository repo, string path, int version, char hashChar) => new()
    {
        Id = FileId.For(repo.Id, path, version),
        WorkspaceId = repo.WorkspaceId,
        RepositoryId = repo.Id,
        Path = path,
        Language = SourceLanguage.CSharp,
        ContentHash = new string(hashChar, 64),
        SizeBytes = 1,
        CommitSha = new string('b', 40),
        ValidFromVersion = version,
        ValidToVersion = null,
    };

    private static async Task RunToSuccessAsync(
        Support.IngestionTestServices host,
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        string sha)
    {
        await EnqueueJobAsync(host.Db, workspaceId, repositoryId, sha);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, Ct);
        await host.Pipeline.RunAsync(claimed!, Ct);
    }

    private static async Task<ClaimedJob> WaitForClaimAsync(IIngestionStore store, CancellationToken ct)
    {
        for (var i = 0; i < 200; i++)
        {
            var job = await store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, ct);
            if (job is not null)
            {
                return job;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), ct);
        }

        throw new TimeoutException("Job was not claimable.");
    }

    private static IngestionJob NewQueuedJob(WorkspaceId ws, RepositoryId repoId, string sha) =>
        new()
        {
            Id = IngestionJobId.New(),
            WorkspaceId = ws,
            RepositoryId = repoId,
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Queued,
            TargetCommitSha = sha,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };

    private static async Task EnqueueJobAsync(
        AppDbContext db,
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        string sha)
    {
        db.IngestionJobs.Add(NewQueuedJob(workspaceId, repositoryId, sha));
        await db.SaveChangesAsync();
    }

    private static async Task<WorkspaceId> SeedWorkspaceOnlyAsync(AppDbContext db)
    {
        await db.IngestionJobs.ExecuteDeleteAsync(Ct);

        var workspace = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(workspace);
        await db.SaveChangesAsync();
        return workspace.Id;
    }

    private static async Task<RepositoryId> SeedRepositoryEntityAsync(AppDbContext db, WorkspaceId ws, string location)
    {
        var repository = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws,
            Name = "repo",
            Location = location,
            DefaultBranch = Support.GitFixtureRepo.DefaultBranch,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(repository);
        await db.SaveChangesAsync();
        return repository.Id;
    }

    private static async Task<(WorkspaceId WorkspaceId, RepositoryId RepositoryId)> SeedRepositoryAsync(
        Support.IngestionTestServices host,
        string location)
    {
        var ws = await SeedWorkspaceOnlyAsync(host.Db);
        host.CurrentWorkspace.WorkspaceId = ws;
        var repoId = await SeedRepositoryEntityAsync(host.Db, ws, location);
        return (ws, repoId);
    }
}
