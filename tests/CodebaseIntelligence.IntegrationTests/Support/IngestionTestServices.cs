using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Infrastructure.Ingestion;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal sealed record IngestionTestServices(
    AsyncServiceScope Scope,
    AppDbContext Db,
    ICurrentWorkspace CurrentWorkspace,
    IIngestionStore Store,
    IngestionPipeline Pipeline,
    FaultInjectingGitConnector Git,
    FaultInjectingIngestionStore FaultStore) : IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await Scope.DisposeAsync();

    public static IngestionTestServices Create(
        string postgresConnectionString,
        string fixturePath,
        IInterceptor? dbInterceptor = null,
        int? batchSize = null,
        int? maxAttempts = null)
    {
        var mirror = Path.Combine(Path.GetTempPath(), "ci-pipe-" + Guid.NewGuid().ToString("N"));
        var values = new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = postgresConnectionString,
            ["ArtifactStore:RootPath"] = Path.Combine(Path.GetTempPath(), "ci-art-" + Guid.NewGuid().ToString("N")),
            ["Git:MirrorRoot"] = mirror,
            ["Git:WorkRoot"] = Path.Combine(Path.GetTempPath(), "ci-work-" + Guid.NewGuid().ToString("N")),
            ["Registration:AllowedLocalRoots:0"] = Path.GetPathRoot(fixturePath)!,
            ["Ingestion:BatchSize"] = (batchSize ?? 500).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Ingestion:MaxAttempts"] = (maxAttempts ?? 3).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Ingestion:RetryBaseDelay"] = "00:00:00.010",
            ["Ingestion:RetryMaxDelay"] = "00:00:00.100",
            ["Ingestion:PollInterval"] = "00:00:01",
            ["Ingestion:LeaseTimeout"] = "00:01:00",
        };

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);

        if (dbInterceptor is not null)
        {
            RemoveServices(services, typeof(DbContextOptions<AppDbContext>), typeof(AppDbContext), typeof(IIngestionStore));
            services.AddDbContext<AppDbContext>((_, options) =>
                options.UseNpgsql(postgresConnectionString).AddInterceptors(dbInterceptor));
            services.AddScoped<IIngestionStore, IngestionStore>();
        }

        services.AddDotNetAnalysis();
        services.AddTypeScriptAnalysis(config);
        services.AddIngestion(config);

        var gitOptions = config.GetSection("Git").Get<GitOptions>()!;
        var innerGit = new GitCliConnector(Options.Create(gitOptions));
        var faultGit = new FaultInjectingGitConnector(innerGit);
        RemoveServices(services, typeof(IGitConnector));
        services.AddSingleton<IGitConnector>(faultGit);

        RemoveServices(services, typeof(IIngestionStore), typeof(IngestionStore));
        services.AddScoped<IngestionStore>();
        services.AddScoped<IIngestionStore>(sp =>
            new FaultInjectingIngestionStore(sp.GetRequiredService<IngestionStore>()));

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var faultStore = (FaultInjectingIngestionStore)scope.ServiceProvider.GetRequiredService<IIngestionStore>();
        return new IngestionTestServices(
            scope,
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<ICurrentWorkspace>(),
            scope.ServiceProvider.GetRequiredService<IIngestionStore>(),
            scope.ServiceProvider.GetRequiredService<IngestionPipeline>(),
            faultGit,
            faultStore);
    }

    private static void RemoveServices(ServiceCollection services, params Type[] serviceTypes)
    {
        foreach (var descriptor in services.Where(d => serviceTypes.Contains(d.ServiceType)).ToList())
        {
            services.Remove(descriptor);
        }
    }
}
