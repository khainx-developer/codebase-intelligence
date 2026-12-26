using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Git;

public sealed class GitChangeDetectionServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Range_selection()
    {
        var h = new Harness { Checkpoint = "A", Head = "C" };
        h.Git.Commits = [Commit("B", "src/b.cs"), Commit("C", "src/c.cs")];

        var result = await h.RunAsync(Ct);

        Assert.Equal(["B", "C"], result.Commits.Select(c => c.Sha));
        Assert.Equal("src/b.cs", result.Commits[0].Files.Single().Path);
        Assert.Equal("src/c.cs", result.Commits[1].Files.Single().Path);
        Assert.Equal("A", h.Git.ListedFrom);
        Assert.Equal("C", h.Git.ListedTo);
        Assert.Equal("A", result.PreviousSha);
        Assert.Equal("C", result.NewCheckpointSha);
    }

    [Fact]
    public async Task No_change()
    {
        var h = new Harness { Checkpoint = "C", Head = "C" };

        var result = await h.RunAsync(Ct);

        Assert.Empty(result.Commits);
        Assert.Equal(0, h.Store.WriteCount);
        Assert.Equal("C", h.Store.Checkpoint);
        Assert.False(h.Git.ListCalled);
    }

    [Fact]
    public async Task First_run_seeds_from_last_indexed_commit()
    {
        var h = new Harness { Checkpoint = null, Head = "H", LastIndexed = "L" };

        var result = await h.RunAsync(Ct);

        Assert.True(result.BaselineRecorded);
        Assert.Empty(result.Commits);
        Assert.Equal("L", h.Store.Checkpoint);
        Assert.Equal(0, h.Store.SaveRangeCalls);
        Assert.False(h.Git.ListCalled);
    }

    [Fact]
    public async Task First_run_without_last_indexed_commit_baselines_at_head()
    {
        var h = new Harness { Checkpoint = null, Head = "H", LastIndexed = null };

        var result = await h.RunAsync(Ct);

        Assert.True(result.BaselineRecorded);
        Assert.Equal("H", result.NewCheckpointSha);
        Assert.Equal("H", h.Store.Checkpoint);
        Assert.Equal(Now, h.Store.LastWrittenAt);
    }

    [Fact]
    public async Task Force_push_rebaselines_at_head_and_logs_repository_id()
    {
        var h = new Harness { Checkpoint = "OLD", Head = "NEW" };
        h.Git.AncestorResult = false;

        var result = await h.RunAsync(Ct);

        Assert.True(result.ForcePushDetected);
        Assert.Empty(result.Commits);
        Assert.Equal("NEW", h.Store.Checkpoint);
        Assert.Equal(0, h.Store.SaveRangeCalls);
        var warning = Assert.Single(h.Logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(h.Repo.Id.ToString(), warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Truncation_checkpoints_at_last_processed_commit()
    {
        var h = new Harness { Checkpoint = "A", Head = "Z", MaxCommits = 2 };
        h.Git.Commits = [Commit("B"), Commit("C")];
        h.Git.Truncated = true;

        var result = await h.RunAsync(Ct);

        Assert.True(result.Truncated);
        Assert.Equal(2, h.Git.ListedMax);
        Assert.Equal("C", h.Store.Checkpoint);
        Assert.Equal("C", result.NewCheckpointSha);
    }

    [Fact]
    public async Task Failure_keeps_checkpoint()
    {
        var h = new Harness { Checkpoint = "A", Head = "C" };
        h.Git.ListException = new InvalidOperationException("git failed");

        await Assert.ThrowsAsync<InvalidOperationException>(() => h.RunAsync(Ct));
        Assert.Equal("A", h.Store.Checkpoint);

        var store = new Harness { Checkpoint = "A", Head = "C" };
        store.Git.Commits = [Commit("B")];
        store.Store.SaveException = new InvalidOperationException("db down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RunAsync(Ct));
        Assert.Equal("A", store.Store.Checkpoint);
    }

    [Fact]
    public async Task Success_advances_checkpoint()
    {
        var h = new Harness { Checkpoint = "A", Head = "C" };
        h.Git.Commits = [Commit("B"), Commit("C")];

        await h.RunAsync(Ct);

        Assert.Equal(1, h.Store.SaveRangeCalls);
        Assert.Equal("A", h.Store.LastExpectedPrevious);
        Assert.Equal("C", h.Store.Checkpoint);
        Assert.Equal(2, h.Store.SavedCommits.Count);
        Assert.Equal(Now, h.Store.LastWrittenAt);
    }

    [Fact]
    public async Task Cas_lost_does_not_report_range_as_new()
    {
        var h = new Harness { Checkpoint = "A", Head = "C" };
        h.Git.Commits = [Commit("B"), Commit("C")];
        h.Store.SaveResult = false;

        var result = await h.RunAsync(Ct);

        Assert.Empty(result.Commits);
        Assert.Equal("A", result.NewCheckpointSha);
        Assert.Equal("A", h.Store.Checkpoint);
    }

    private static GitCommitInfo Commit(string sha, params string[] paths) =>
        new(sha, [], "n", "e@x", Now, Now, "s", [.. paths.Select(p => new GitFileChange(p, null, GitFileChangeType.Modified))]);

    private sealed class Harness
    {
        public string? Checkpoint { get => Store.Checkpoint; set => Store.Checkpoint = value; }

        public string Head { get; set; } = "H";

        public string? LastIndexed { get; set; }

        public int MaxCommits { get; set; } = 500;

        public FakeGit Git { get; } = new();

        public FakeStore Store { get; } = new();

        public CapturingLogger<GitChangeDetectionService> Logger { get; } = new();

        public Repository Repo { get; } = new()
        {
            Id = RepositoryId.New(),
            WorkspaceId = WorkspaceId.New(),
            Name = "r",
            Location = "loc",
        };

        public Task<ChangeDetectionResult> RunAsync(CancellationToken ct)
        {
            Repo.LastIndexedCommit = LastIndexed;
            Git.Head = Head;
            var service = new GitChangeDetectionService(
                Git,
                Store,
                Options.Create(new ChangeDetectionOptions { MaxCommitsPerRun = MaxCommits }),
                new FixedClock(Now),
                Logger);
            return service.DetectAsync(Repo, ct);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeGit : IGitConnector
    {
        public string Head { get; set; } = "H";

        public IReadOnlyList<GitCommitInfo> Commits { get; set; } = [];

        public bool Truncated { get; set; }

        public bool AncestorResult { get; set; } = true;

        public Exception? ListException { get; set; }

        public bool ListCalled { get; private set; }

        public string? ListedFrom { get; private set; }

        public string? ListedTo { get; private set; }

        public int ListedMax { get; private set; }

        public Task<MirrorInfo> EnsureMirrorAsync(RepositoryId repository, string location, CancellationToken ct) =>
            Task.FromResult(new MirrorInfo("m", false));

        public Task<string> ResolveCommitAsync(RepositoryId repository, string refOrSha, CancellationToken ct) =>
            Task.FromResult(Head);

        public Task<GitTreeListing> ListFilesAsync(RepositoryId repository, string commitSha, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IGitCheckout> CheckoutAsync(RepositoryId repository, string commitSha, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<GitCommitRange> ListCommitsAsync(RepositoryId repository, string? fromShaExclusive, string toSha, int max, CancellationToken ct)
        {
            ListCalled = true;
            ListedFrom = fromShaExclusive;
            ListedTo = toSha;
            ListedMax = max;
            return ListException is not null
                ? throw ListException
                : Task.FromResult(new GitCommitRange(Commits, Truncated));
        }

        public Task<bool> IsAncestorAsync(RepositoryId repository, string ancestorSha, string descendantSha, CancellationToken ct) =>
            Task.FromResult(AncestorResult);
    }

    private sealed class FakeStore : IGitChangeStore
    {
        public string? Checkpoint { get; set; }

        public bool SaveResult { get; set; } = true;

        public Exception? SaveException { get; set; }

        public int SaveRangeCalls { get; private set; }

        public int WriteCount { get; private set; }

        public string? LastExpectedPrevious { get; private set; }

        public DateTimeOffset LastWrittenAt { get; private set; }

        public IReadOnlyList<GitCommitInfo> SavedCommits { get; private set; } = [];

        public Task<string?> GetCheckpointAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
            Task.FromResult(Checkpoint);

        public Task<bool> SaveRangeAsync(
            WorkspaceId workspace,
            RepositoryId repository,
            string? expectedPreviousSha,
            IReadOnlyList<GitCommitInfo> commits,
            string newCheckpointSha,
            DateTimeOffset completedAt,
            CancellationToken ct)
        {
            SaveRangeCalls++;
            WriteCount++;
            LastExpectedPrevious = expectedPreviousSha;
            if (SaveException is not null)
            {
                throw SaveException;
            }

            if (SaveResult)
            {
                SavedCommits = commits;
                Checkpoint = newCheckpointSha;
                LastWrittenAt = completedAt;
            }

            return Task.FromResult(SaveResult);
        }

        public Task<bool> SetBaselineAsync(
            WorkspaceId workspace,
            RepositoryId repository,
            string? expectedPreviousSha,
            string sha,
            DateTimeOffset at,
            CancellationToken ct)
        {
            WriteCount++;
            Checkpoint = sha;
            LastWrittenAt = at;
            return Task.FromResult(true);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
