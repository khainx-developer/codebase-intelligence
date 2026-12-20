using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Ingestion;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class GitListingTests
{
    // Large enough that `cat-file --batch` output and its input both exceed the pipe buffers.
    // Before the fix, writing the input first deadlocked the listing, so this test hit its timeout.
    [Fact(Timeout = 60_000)]
    public async Task Listing_a_commit_with_many_blobs_completes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var fixture = new GitFixtureRepo();
        for (var i = 0; i < 400; i++)
        {
            fixture.Write($"src/File{i:D3}.txt", new string((char)('a' + i % 26), 4096));
        }

        var sha = fixture.Commit("many files");
        var root = Path.Combine(Path.GetTempPath(), "ci-listing-" + Guid.NewGuid().ToString("N"));
        var git = new GitCliConnector(Options.Create(new GitOptions
        {
            MirrorRoot = Path.Combine(root, "mirrors"),
            WorkRoot = Path.Combine(root, "work"),
            ProcessTimeout = TimeSpan.FromSeconds(30),
        }));
        var repo = RepositoryId.New();

        await git.EnsureMirrorAsync(repo, fixture.Path, ct);
        var listing = await git.ListFilesAsync(repo, sha, ct);

        Assert.Equal(400, listing.Included.Count);
    }
}
