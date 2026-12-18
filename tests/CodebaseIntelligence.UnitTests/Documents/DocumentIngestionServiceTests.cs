using System.Text;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Connectors.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.UnitTests.Jira;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class DocumentIngestionServiceTests : IDisposable
{
    private static readonly byte[] InvalidUtf8 = [0xFF, 0xFE, 0x41];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ci-ingest-" + Guid.NewGuid().ToString("N"));
    private readonly RepositoryId _repository = RepositoryId.New();
    private readonly CapturedLogs _logs = new();
    private readonly FakeDocumentStore _store = new();

    public DocumentIngestionServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Write(string relativePath, string content) => Write(relativePath, Encoding.UTF8.GetBytes(content));

    private string Write(string relativePath, byte[] content)
    {
        var full = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        return full;
    }

    private DocumentIngestionService Service(Action<DocumentOptions>? configure = null)
    {
        var options = new DocumentOptions
        {
            Enabled = true,
            WorkspaceId = Guid.NewGuid().ToString(),
            RepositoryId = _repository.Value.ToString(),
            RepositoryRoot = _root,
            Paths = ["."],
        };
        configure?.Invoke(options);
        return new DocumentIngestionService(
            new MarkdownFileScanner(),
            _store,
            Options.Create(options),
            new CapturingLogger<DocumentIngestionService>(_logs));
    }

    [Fact]
    public async Task Oversize_and_invalid_utf8_files_are_seen_but_not_snapshotted()
    {
        Write("ok.md", "# Ok\n\nbody");
        Write("big.md", "# Big\n\n" + new string('x', 200));
        Write("bad.md", InvalidUtf8);

        var result = await Service(o => o.MaxFileBytes = 100).IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken);

        var call = Assert.Single(_store.Calls);
        Assert.Equal(_repository, call.Repository);
        Assert.True(call.FoundAnyFile);
        Assert.Equal(["ok.md"], call.Documents.Select(d => d.SourcePath));
        Assert.Equal(["bad.md", "big.md", "ok.md"], call.SeenPaths.Order(StringComparer.Ordinal));
        Assert.Equal(new DocumentIngestionResult(Documents: 1, Sections: 1, SkippedFiles: 2), result);

        var warnings = _logs.Lines.Where(l => l.StartsWith("Warning:", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Single(warnings, w => w.Contains("big.md", StringComparison.Ordinal));
        Assert.Single(warnings, w => w.Contains("bad.md", StringComparison.Ordinal));
        Assert.DoesNotContain(_logs.Lines, l => l.Contains("xxxx", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Empty_run_calls_store_once_with_foundAnyFile_false()
    {
        var result = await Service().IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken);

        var call = Assert.Single(_store.Calls);
        Assert.False(call.FoundAnyFile);
        Assert.Empty(call.Documents);
        Assert.Empty(call.SeenPaths);
        Assert.Equal(new DocumentIngestionResult(Documents: 0, Sections: 0, SkippedFiles: 0), result);
    }

    [Fact]
    public async Task All_files_skipped_run_reports_foundAnyFile_false()
    {
        Write("big.md", "# Big\n\n" + new string('x', 200));

        await Service(o => o.MaxFileBytes = 100).IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken);

        var call = Assert.Single(_store.Calls);
        Assert.False(call.FoundAnyFile);
        Assert.Empty(call.Documents);
        Assert.Equal(["big.md"], call.SeenPaths);
    }

    [Fact]
    public async Task Exceeding_max_files_fails_without_calling_the_store()
    {
        Write("a.md", "# A");
        Write("b.md", "# B");
        Write("c.md", "# C");

        await Assert.ThrowsAsync<DocumentIngestionException>(() =>
            Service(o => o.MaxFilesPerRun = 2).IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken));

        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task Exceeding_max_total_bytes_fails_without_calling_the_store()
    {
        Write("a.md", "# A\n\n" + new string('a', 60));
        Write("b.md", "# B\n\n" + new string('b', 60));

        await Assert.ThrowsAsync<DocumentIngestionException>(() =>
            Service(o => o.MaxTotalBytes = 100).IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken));

        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task Read_failure_never_calls_the_store()
    {
        Write("a.md", "# A");
        var locked = Write("locked.md", "# Locked");
        await using var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await Assert.ThrowsAsync<IOException>(() =>
            Service().IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken));

        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task Cancelled_token_never_calls_the_store()
    {
        Write("a.md", "# A");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service().IngestAsync(WorkspaceId.New(), cts.Token));

        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task Crlf_and_lf_versions_of_a_file_produce_the_same_hash()
    {
        Write("lf.md", "# Title\n\nbody line\n\n## Next\n\nmore\n");
        Write("crlf.md", "# Title\r\n\r\nbody line\r\n\r\n## Next\r\n\r\nmore\r\n");

        await Service().IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken);

        var documents = Assert.Single(_store.Calls).Documents.ToDictionary(d => d.SourcePath);
        Assert.Equal(2, documents.Count);
        Assert.Equal(documents["lf.md"].ContentHash, documents["crlf.md"].ContentHash);
        Assert.Equal(documents["lf.md"].Sections, documents["crlf.md"].Sections);
    }

    [Fact]
    public async Task Source_paths_are_relative_with_forward_slashes()
    {
        Write("docs/guide/a.md", "# A");
        Write("docs/b.md", "# B");

        await Service(o => o.Paths = ["docs"]).IngestAsync(WorkspaceId.New(), TestContext.Current.CancellationToken);

        var call = Assert.Single(_store.Calls);
        Assert.Equal(["docs/b.md", "docs/guide/a.md"], call.Documents.Select(d => d.SourcePath).Order(StringComparer.Ordinal));
        Assert.All(call.SeenPaths, p =>
        {
            Assert.DoesNotContain('\\', p);
            Assert.False(Path.IsPathRooted(p));
        });
    }

    private sealed class FakeDocumentStore : IDocumentStore
    {
        public List<(WorkspaceId Workspace, RepositoryId Repository, IReadOnlyList<DocumentSnapshot> Documents, IReadOnlySet<string> SeenPaths, bool FoundAnyFile)> Calls { get; } = [];

        public Task SaveRunAsync(
            WorkspaceId workspace,
            RepositoryId repository,
            IReadOnlyList<DocumentSnapshot> documents,
            IReadOnlySet<string> seenPaths,
            bool foundAnyFile,
            CancellationToken ct)
        {
            Calls.Add((workspace, repository, documents, seenPaths, foundAnyFile));
            return Task.CompletedTask;
        }
    }
}
