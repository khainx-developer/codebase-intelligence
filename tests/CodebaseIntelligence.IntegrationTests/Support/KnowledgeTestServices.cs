using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Infrastructure.Artifacts;
using CodebaseIntelligence.Infrastructure.Ingestion;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Knowledge.Indexing;
using CodebaseIntelligence.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal sealed record KnowledgeTestServices(
    AsyncServiceScope Scope,
    AppDbContext Db,
    ICurrentWorkspace CurrentWorkspace,
    IIngestionStore Store,
    IngestionPipeline Pipeline,
    KnowledgeIndexer Indexer,
    IKnowledgeIndexStore IndexStore,
    IChunkSearchStore ChunkSearch,
    IKnowledgeContextService ContextService,
    IEmbeddingProvider Embeddings,
    IKnowledgeQueryService Query,
    IInterpretationStore Interpretations,
    IInterpretationReviewService Review) : IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await Scope.DisposeAsync();

    public static KnowledgeTestServices Create(string postgresConnectionString, string fixturePath, Action<IServiceCollection>? configure = null)
    {
        var mirror = Path.Combine(Path.GetTempPath(), "ci-know-" + Guid.NewGuid().ToString("N"));
        var values = new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = postgresConnectionString,
            ["ArtifactStore:RootPath"] = Path.Combine(Path.GetTempPath(), "ci-art-" + Guid.NewGuid().ToString("N")),
            ["Git:MirrorRoot"] = mirror,
            ["Git:WorkRoot"] = Path.Combine(Path.GetTempPath(), "ci-work-" + Guid.NewGuid().ToString("N")),
            ["Registration:AllowedLocalRoots:0"] = Path.GetPathRoot(fixturePath)!,
            ["Ingestion:BatchSize"] = "500",
            ["Ingestion:MaxAttempts"] = "3",
            ["Ingestion:RetryBaseDelay"] = "00:00:00.010",
            ["Ingestion:RetryMaxDelay"] = "00:00:00.100",
            ["Ingestion:PollInterval"] = "00:00:01",
            ["Ingestion:LeaseTimeout"] = "00:01:00",
        };

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        RemoveServices(services, typeof(IArtifactStore), typeof(LocalFileArtifactStore));
        services.AddSingleton<LocalFileArtifactStore>();
        services.AddSingleton<IArtifactStore>(sp =>
            new GitBlobArtifactStore(sp.GetRequiredService<LocalFileArtifactStore>(), fixturePath));
        services.AddDotNetAnalysis();
        services.AddTypeScriptAnalysis(config);
        services.AddIngestion(config);
        services.AddKnowledge(config);
        services.AddRetrieval();

        var gitOptions = config.GetSection("Git").Get<GitOptions>()!;
        RemoveServices(services, typeof(IGitConnector));
        services.AddSingleton<IGitConnector>(new GitCliConnector(Options.Create(gitOptions)));

        RemoveServices(services, typeof(IIngestionStore), typeof(IngestionStore));
        services.AddScoped<IngestionStore>();
        services.AddScoped<IIngestionStore>(sp => sp.GetRequiredService<IngestionStore>());

        configure?.Invoke(services);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        return new KnowledgeTestServices(
            scope,
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<ICurrentWorkspace>(),
            sp.GetRequiredService<IIngestionStore>(),
            sp.GetRequiredService<IngestionPipeline>(),
            sp.GetRequiredService<KnowledgeIndexer>(),
            sp.GetRequiredService<IKnowledgeIndexStore>(),
            sp.GetRequiredService<IChunkSearchStore>(),
            sp.GetRequiredService<IKnowledgeContextService>(),
            sp.GetRequiredService<IEmbeddingProvider>(),
            sp.GetRequiredService<IKnowledgeQueryService>(),
            sp.GetRequiredService<IInterpretationStore>(),
            sp.GetRequiredService<IInterpretationReviewService>());
    }

    public async Task IndexPendingRepositoriesAsync(CancellationToken ct)
    {
        var repos = await IndexStore.FindRepositoriesNeedingIndexAsync(ct);
        foreach (var repo in repos)
        {
            await Indexer.IndexRepositoryAsync(repo, ct);
        }
    }

    public static async Task<(WorkspaceId WorkspaceId, RepositoryId RepositoryId)> SeedWorkspaceAndRepoAsync(
        KnowledgeTestServices host,
        string location,
        CancellationToken ct)
    {
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = "w-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.Add(ws);
        host.CurrentWorkspace.WorkspaceId = ws.Id;
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws.Id,
            Name = "payments",
            Location = location,
            DefaultBranch = GitFixtureRepo.DefaultBranch,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        host.Db.Add(repo);
        await host.Db.SaveChangesAsync(ct);
        return (ws.Id, repo.Id);
    }

    public static async Task RunIngestionSuccessAsync(
        KnowledgeTestServices host,
        WorkspaceId ws,
        RepositoryId repoId,
        string commitSha,
        CancellationToken ct)
    {
        host.Db.IngestionJobs.Add(new IngestionJob
        {
            Id = IngestionJobId.New(),
            WorkspaceId = ws,
            RepositoryId = repoId,
            Type = IngestionJobType.FullIndex,
            Status = IngestionJobStatus.Queued,
            TargetCommitSha = commitSha,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        });
        await host.Db.SaveChangesAsync(ct);
        var claimed = await host.Store.ClaimNextAsync(TimeSpan.FromMinutes(1), 3, ct);
        Assert.NotNull(claimed);
        await host.Pipeline.RunAsync(claimed, ct);
        var job = await host.Db.IngestionJobs.AsNoTracking().SingleAsync(j => j.Id == claimed.JobId, ct);
        Assert.Equal(IngestionJobStatus.Succeeded, job.Status);
    }

    private static void RemoveServices(ServiceCollection services, params Type[] serviceTypes)
    {
        foreach (var descriptor in services.Where(d => serviceTypes.Contains(d.ServiceType)).ToList())
        {
            services.Remove(descriptor);
        }
    }
}
