using System.Text;
using CodebaseIntelligence.Ingestion;

namespace CodebaseIntelligence.UnitTests;

public sealed class LsTreeParserTests
{
    [Fact]
    public void Parses_z_record_with_spaces_and_utf8_path()
    {
        var line = "100644 blob abcdef0123456789abcdef0123456789abcdef 42\tpath with spaces/naïve.cs\0";
        var bytes = Encoding.UTF8.GetBytes(line);
        var record = GitCliConnector.ParseLsTree(bytes).Single();

        Assert.Equal("path with spaces/naïve.cs", record.Path);
        Assert.Equal("abcdef0123456789abcdef0123456789abcdef", record.BlobSha);
        Assert.Equal(42, record.Size);
    }

    [Fact]
    public void Commit_entry_has_negative_size()
    {
        var line = "160000 commit abcdef0123456789abcdef0123456789abcdef -\tsub\0";
        var bytes = Encoding.UTF8.GetBytes(line);
        var record = GitCliConnector.ParseLsTree(bytes).Single();
        Assert.Equal(-1, record.Size);
        Assert.Equal("commit", record.Type);
    }

    [Fact]
    public void Symlink_mode_is_parsed()
    {
        var line = "120000 blob abcdef0123456789abcdef0123456789abcdef -\tlink\0";
        var bytes = Encoding.UTF8.GetBytes(line);
        var record = GitCliConnector.ParseLsTree(bytes).Single();
        Assert.Equal("120000", record.Mode);
    }
}
