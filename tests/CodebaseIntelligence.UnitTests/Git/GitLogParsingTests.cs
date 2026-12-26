using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Ingestion;

namespace CodebaseIntelligence.UnitTests.Git;

public sealed class GitLogParsingTests
{
    [Fact]
    public void Name_status_parsing()
    {
        const string log =
            "\u001eaaa\u001fppp qqq\u001fAda\u001fada@x.io\u001f2026-12-01T10:00:00+00:00\u001f2026-12-01T11:00:00+00:00\u001fAdd things\n"
            + "\n"
            + "A\tsrc/new.cs\n"
            + "M\tsrc/changed.cs\n"
            + "D\tsrc/gone.cs\n"
            + "R100\tsrc/old name.cs\tsrc/renamed.cs\n"
            + "C75\tsrc/orig.cs\tsrc/copy.cs\n"
            + "T\tsrc/link.cs\n";

        var commit = Assert.Single(GitCliConnector.ParseLog(log));

        Assert.Equal("aaa", commit.Sha);
        Assert.Equal(["ppp", "qqq"], commit.ParentShas);
        Assert.Equal("Add things", commit.Subject);
        Assert.Equal(TimeSpan.FromHours(1), commit.CommittedAt - commit.AuthoredAt);
        Assert.Collection(
            commit.Files,
            f => Assert.Equal(("src/new.cs", null, GitFileChangeType.Added), (f.Path, f.OldPath, f.ChangeType)),
            f => Assert.Equal(("src/changed.cs", null, GitFileChangeType.Modified), (f.Path, f.OldPath, f.ChangeType)),
            f => Assert.Equal(("src/gone.cs", null, GitFileChangeType.Deleted), (f.Path, f.OldPath, f.ChangeType)),
            f => Assert.Equal(("src/renamed.cs", "src/old name.cs", GitFileChangeType.Renamed), (f.Path, f.OldPath, f.ChangeType)),
            f => Assert.Equal(("src/copy.cs", "src/orig.cs", GitFileChangeType.Copied), (f.Path, f.OldPath, f.ChangeType)),
            f => Assert.Equal(("src/link.cs", null, GitFileChangeType.TypeChanged), (f.Path, f.OldPath, f.ChangeType)));
    }

    [Fact]
    public void Multiple_commits_keep_order_and_files_separate()
    {
        const string log =
            "\u001e1\u001f\u001fn\u001fe\u001f2026-12-01T10:00:00+00:00\u001f2026-12-01T10:00:00+00:00\u001fone\n\nA\ta.cs\n"
            + "\u001e2\u001f1\u001fn\u001fe\u001f2026-12-02T10:00:00+00:00\u001f2026-12-02T10:00:00+00:00\u001ftwo\n\nM\tb.cs\n";

        var commits = GitCliConnector.ParseLog(log);

        Assert.Equal(["1", "2"], commits.Select(c => c.Sha));
        Assert.Empty(commits[0].ParentShas);
        Assert.Equal("a.cs", commits[0].Files.Single().Path);
        Assert.Equal("b.cs", commits[1].Files.Single().Path);
    }
}
