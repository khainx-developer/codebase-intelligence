using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class GitCliConnectorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ResolveCommit_matches_rev_parse()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        var sha = fixture.Commit("c1");

        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        var resolved = await connector.ResolveCommitAsync(repoId, Support.GitFixtureRepo.DefaultBranch, Ct);
        Assert.Equal(sha, resolved);
        Assert.Equal(40, resolved.Length);
    }

    [Fact]
    public async Task Enumeration_excludes_fixture_noise()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "class A {}");
        fixture.Write(".git/x", "ignored");
        fixture.Write("bin/y.dll", "ignored");
        fixture.Write("obj/z.cs", "ignored");
        fixture.Write("node_modules/m/index.js", "ignored");
        fixture.Write("large.txt", new string('x', 1_048_577));
        fixture.Write("binary.bin", "before\0after");
        var sha = fixture.Commit("all");

        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        var listing = await connector.ListFilesAsync(repoId, sha, Ct);

        Assert.Equal(["src/a.cs"], listing.Included.Select(i => i.Path).ToArray());
        Assert.True(listing.Excluded.Count >= 5);
    }

    [Fact]
    public async Task Mirror_is_reused_on_second_fetch()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "v1");
        var sha1 = fixture.Commit("c1");

        var root = Path.Combine(Path.GetTempPath(), "ci-mirror-" + Guid.NewGuid().ToString("N"));
        var connector = NewConnector(fixture.Path, root);
        var repoId = RepositoryId.New();
        var first = await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        Assert.True(first.Created);

        var second = await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        Assert.False(second.Created);
        Assert.Single(Directory.GetDirectories(root));

        fixture.Write("src/b.cs", "v2");
        var sha2 = fixture.Commit("c2");
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        var resolved = await connector.ResolveCommitAsync(repoId, sha2, Ct);
        Assert.Equal(sha2, resolved);
        Assert.NotEqual(sha1, sha2);
    }

    [Fact]
    public async Task Unknown_ref_throws_permanent_exception()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("a.cs", "x");
        fixture.Commit("c");
        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        await Assert.ThrowsAsync<IngestionPermanentException>(
            () => connector.ResolveCommitAsync(repoId, "not-a-real-ref", Ct));
    }

    [Fact]
    public async Task ListCommits_returns_oldest_first_with_parents_and_paths()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("src/a.cs", "one");
        var sha1 = fixture.Commit("c1");
        fixture.Write("src/b.cs", "two");
        fixture.Write("src/a.cs", "one changed");
        var sha2 = fixture.Commit("c2");
        fixture.Delete("src/b.cs");
        var sha3 = fixture.Commit("c3");

        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);

        var range = await connector.ListCommitsAsync(repoId, sha1, sha3, 10, Ct);

        Assert.False(range.Truncated);
        Assert.Equal([sha2, sha3], range.Commits.Select(c => c.Sha));
        Assert.Equal([sha1], range.Commits[0].ParentShas);
        Assert.Equal([sha2], range.Commits[1].ParentShas);
        Assert.Equal("c2", range.Commits[0].Subject);
        Assert.Contains(range.Commits[0].Files, f => f.Path == "src/b.cs" && f.ChangeType == GitFileChangeType.Added);
        Assert.Contains(range.Commits[0].Files, f => f.Path == "src/a.cs" && f.ChangeType == GitFileChangeType.Modified);
        var deleted = Assert.Single(range.Commits[1].Files);
        Assert.Equal(("src/b.cs", GitFileChangeType.Deleted), (deleted.Path, deleted.ChangeType));

        var all = await connector.ListCommitsAsync(repoId, null, sha3, 10, Ct);
        Assert.Equal([sha1, sha2, sha3], all.Commits.Select(c => c.Sha));
    }

    [Fact]
    public async Task ListCommits_truncation_keeps_the_oldest_commits()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("a.cs", "0");
        var baseSha = fixture.Commit("base");
        fixture.Write("a.cs", "1");
        var sha1 = fixture.Commit("c1");
        fixture.Write("a.cs", "2");
        var sha2 = fixture.Commit("c2");
        fixture.Write("a.cs", "3");
        var sha3 = fixture.Commit("c3");

        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);

        var range = await connector.ListCommitsAsync(repoId, baseSha, sha3, 2, Ct);

        Assert.True(range.Truncated);
        Assert.Equal([sha1, sha2], range.Commits.Select(c => c.Sha));
    }

    [Fact]
    public async Task IsAncestor_is_false_after_history_rewrite()
    {
        using var fixture = new Support.GitFixtureRepo();
        fixture.Write("a.cs", "0");
        var sha1 = fixture.Commit("c1");
        fixture.Write("a.cs", "1");
        var sha2 = fixture.Commit("c2");

        var connector = NewConnector(fixture.Path);
        var repoId = RepositoryId.New();
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);
        Assert.True(await connector.IsAncestorAsync(repoId, sha1, sha2, Ct));
        Assert.False(await connector.IsAncestorAsync(repoId, sha2, sha1, Ct));

        ResetHard(fixture.Path, sha1);
        fixture.Write("a.cs", "rewritten");
        var rewritten = fixture.Commit("c2 rewritten");
        Assert.NotEqual(sha2, rewritten);
        await connector.EnsureMirrorAsync(repoId, fixture.Path, Ct);

        Assert.False(await connector.IsAncestorAsync(repoId, sha2, rewritten, Ct));
    }

    private static void ResetHard(string repoPath, string sha)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git")
        {
            ArgumentList = { "-C", repoPath, "reset", "--hard", sha },
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static GitCliConnector NewConnector(string fixturePath, string? mirrorRoot = null) =>
        new GitCliConnector(Options.Create(new GitOptions
        {
            MirrorRoot = mirrorRoot ?? Path.Combine(Path.GetTempPath(), "ci-mirror-" + Guid.NewGuid().ToString("N")),
            MaxFileSizeBytes = 1_048_576,
            ProcessTimeout = TimeSpan.FromMinutes(2),
        }));
}
