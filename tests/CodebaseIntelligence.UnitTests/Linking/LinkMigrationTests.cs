using System.Text.RegularExpressions;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed partial class LinkMigrationTests
{
    [Fact]
    public void Migration_touches_only_relationships_and_adds_no_Origin_value()
    {
        var up = UpMethodText();

        var calls = BuilderCall().Matches(up).Select(m => m.Groups[1].Value).Distinct().Order().ToArray();
        Assert.Equal(["AddCheckConstraint", "AddColumn"], calls);

        var tables = TableName().Matches(up).Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.Equal(["relationships"], tables);

        var column = Assert.Single(ColumnName().Matches(up));
        Assert.Equal("LinkEvidence", column.Groups[1].Value);
        Assert.Contains("nullable: true", up, StringComparison.Ordinal);

        // Enums are stored as text, so a new Origin value needs no migration; the migration must not touch Origin data.
        Assert.DoesNotContain("InsertData", up, StringComparison.Ordinal);
        Assert.DoesNotContain("Sql(", up, StringComparison.Ordinal);
        Assert.DoesNotContain("AiInferred", up, StringComparison.Ordinal);
    }

    private static string UpMethodText()
    {
        var migrations = Path.Combine(RepoRoot(), "src", "CodebaseIntelligence.Infrastructure", "Persistence", "Migrations");
        var file = Assert.Single(Directory.GetFiles(migrations, "*_AddRelationshipLinkEvidence.cs"));
        var text = File.ReadAllText(file);

        var down = text.IndexOf("protected override void Down", StringComparison.Ordinal);
        Assert.True(down > 0, "Down method not found in the AddRelationshipLinkEvidence migration.");
        return text[..down];
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CodebaseIntelligence.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }

    [GeneratedRegex(@"migrationBuilder\.(\w+)(?:<[^>]+>)?\(")]
    private static partial Regex BuilderCall();

    [GeneratedRegex(@"table:\s*""([^""]+)""")]
    private static partial Regex TableName();

    [GeneratedRegex(@"AddColumn<[^>]+>\(\s*name:\s*""([^""]+)""")]
    private static partial Regex ColumnName();
}
