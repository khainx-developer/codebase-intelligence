using System.Net;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Connectors.GitHub;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.UnitTests.Jira;
using CodebaseIntelligence.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static CodebaseIntelligence.UnitTests.GitHub.GitHubFixtures;

namespace CodebaseIntelligence.UnitTests.GitHub;

/// <summary>AC8: one failing repository or source never stops the next one in the same cycle.</summary>
public sealed class WorkerIsolationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string RemoteSecret = "test-pat-not-real-remote";

    private static Repository NewRepo(string name) => new()
    {
        Id = RepositoryId.New(),
        WorkspaceId = WorkspaceId.New(),
        Name = name,
        Location = "loc-" + name,
    };

    [Fact]
    public async Task A_failing_repository_does_not_stop_change_detection_of_the_next()
    {
        var failing = NewRepo("first");
        var healthy = NewRepo("second");
        var git = new ThrowingGit(failing.Id);
        var store = new RecordingChangeStore();
        var logs = new CapturedLogs();
        var services = new ServiceCollection();
        services.AddSingleton<IPolledRepositorySource>(new FixedRepositories([failing, healthy]));
        services.AddSingleton<IGitConnector>(git);
        services.AddSingleton<IGitChangeStore>(store);
        services.AddSingleton(Options.Create(new ChangeDetectionOptions()));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<GitChangeDetectionService>>(new CapturingLogger<GitChangeDetectionService>(logs));
        services.AddScoped<GitChangeDetectionService>();
        await using var provider = services.BuildServiceProvider();
        var worker = new GitChangePollingWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ChangeDetectionOptions()),
            TimeProvider.System,
            new CapturingLogger<GitChangePollingWorker>(logs));

        await worker.RunCycleAsync(Ct);

        Assert.Equal([failing.Id, healthy.Id], git.Mirrored);
        Assert.Equal([healthy.Id], store.Baselines);
        var error = Assert.Single(logs.Lines, l => l.StartsWith("Error:", StringComparison.Ordinal));
        Assert.Contains(failing.Id.ToString(), error, StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), error, StringComparison.Ordinal);
        Assert.All(logs.Lines, l => Assert.DoesNotContain(RemoteSecret, l));
    }

    [Fact]
    public async Task A_failing_github_source_does_not_stop_the_next_and_a_source_without_a_token_is_skipped()
    {
        var failing = SourceFor("boom");
        var healthy = SourceFor("fine");
        var noToken = SourceFor("silent");
        var secrets = new FakeSecretStore();
        secrets.Values[failing.SecretName] = Token;
        secrets.Values[healthy.SecretName] = Token;
        var routed = new StubHandler(request => request.RequestUri!.AbsolutePath.Contains("/boom/", StringComparison.Ordinal)
            ? GitHubApi.Status(HttpStatusCode.Forbidden)
            : StubHandler.Json("[]"));
        var pullStore = new FakePullRequestStore();
        var logs = new CapturedLogs();
        var services = new ServiceCollection();
        services.AddSingleton<IGitHubSourceStore>(new FixedSources([failing, healthy, noToken]));
        services.AddSingleton<ISecretStore>(secrets);
        services.AddSingleton<IPullRequestStore>(pullStore);
        services.AddSingleton(GitHubApi.Client(routed, logs: logs));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<GitHubSyncService>>(new CapturingLogger<GitHubSyncService>(logs));
        services.AddScoped<GitHubSyncService>();
        await using var provider = services.BuildServiceProvider();
        var worker = new GitHubSyncWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ChangeDetectionOptions()),
            TimeProvider.System,
            new CapturingLogger<GitHubSyncWorker>(logs));

        await worker.RunCycleAsync(Ct);

        Assert.Equal(1, pullStore.SaveCalls);
        Assert.Equal(2, routed.Requests.Count);
        Assert.DoesNotContain(routed.Requests, r => r.RequestUri!.AbsolutePath.Contains("/silent/", StringComparison.Ordinal));
        var error = Assert.Single(logs.Lines, l => l.StartsWith("Error:", StringComparison.Ordinal));
        Assert.Contains(failing.RepositoryId.ToString(), error, StringComparison.Ordinal);
        Assert.Contains(nameof(GitHubApiException), error, StringComparison.Ordinal);
        var skipped = Assert.Single(logs.Lines, l => l.StartsWith("Warning:", StringComparison.Ordinal));
        Assert.Contains(noToken.Id.ToString(), skipped, StringComparison.Ordinal);
        Assert.All(logs.Lines, l => Assert.DoesNotContain(Token, l));
    }

    private static GitHubSource SourceFor(string name) => new()
    {
        Id = GitHubSourceId.New(),
        WorkspaceId = WorkspaceId.New(),
        RepositoryId = RepositoryId.New(),
        Owner = "acme",
        Name = name,
        Enabled = true,
        CreatedAt = T0,
        UpdatedAt = T0,
    };

    private sealed class FixedRepositories(IReadOnlyList<Repository> repositories) : IPolledRepositorySource
    {
        public Task<IReadOnlyList<Repository>> ListAllAsync(CancellationToken ct) => Task.FromResult(repositories);
    }

    private sealed class FixedSources(IReadOnlyList<GitHubSource> sources) : IGitHubSourceStore
    {
        public Task<IReadOnlyList<GitHubSource>> ListEnabledAsync(CancellationToken ct) => Task.FromResult(sources);

        public Task<IReadOnlyList<GitHubSource>> ListAsync(WorkspaceId workspace, CancellationToken ct) => throw new NotSupportedException();

        public Task<GitHubSource?> GetAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> RepositoryHasSourceAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> RepositoryExistsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) => throw new NotSupportedException();

        public Task AddAsync(GitHubSource source, CancellationToken ct) => throw new NotSupportedException();

        public Task UpdateAsync(GitHubSource source, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(WorkspaceId workspace, GitHubSourceId id, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingGit(RepositoryId failing) : IGitConnector
    {
        public List<RepositoryId> Mirrored { get; } = [];

        public Task<MirrorInfo> EnsureMirrorAsync(RepositoryId repository, string location, CancellationToken ct)
        {
            Mirrored.Add(repository);
            return repository == failing
                ? throw new InvalidOperationException($"clone failed for https://host/repo.git (credential {RemoteSecret})")
                : Task.FromResult(new MirrorInfo("m", false));
        }

        public Task<string> ResolveCommitAsync(RepositoryId repository, string refOrSha, CancellationToken ct) => Task.FromResult("head");

        public Task<GitTreeListing> ListFilesAsync(RepositoryId repository, string commitSha, CancellationToken ct) => throw new NotSupportedException();

        public Task<IGitCheckout> CheckoutAsync(RepositoryId repository, string commitSha, CancellationToken ct) => throw new NotSupportedException();

        public Task<GitCommitRange> ListCommitsAsync(RepositoryId repository, string? fromShaExclusive, string toSha, int max, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> IsAncestorAsync(RepositoryId repository, string ancestorSha, string descendantSha, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingChangeStore : IGitChangeStore
    {
        public List<RepositoryId> Baselines { get; } = [];

        public Task<string?> GetCheckpointAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) => Task.FromResult<string?>(null);

        public Task<bool> SaveRangeAsync(WorkspaceId workspace, RepositoryId repository, string? expectedPreviousSha, IReadOnlyList<GitCommitInfo> commits, string newCheckpointSha, DateTimeOffset completedAt, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> SetBaselineAsync(WorkspaceId workspace, RepositoryId repository, string? expectedPreviousSha, string sha, DateTimeOffset at, CancellationToken ct)
        {
            Baselines.Add(repository);
            return Task.FromResult(true);
        }
    }
}
