using System.Text.RegularExpressions;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed partial class DocumentMigrationTests
{
    [Fact]
    public void AddDocuments_up_only_creates_tables_and_indexes()
    {
        var up = UpMethodText();

        var createdTables = CreateTableName().Matches(up).Select(m => m.Groups[1].Value).Order().ToArray();
        Assert.Equal(["documents", "sections"], createdTables);
        Assert.Contains("migrationBuilder.CreateIndex(", up, StringComparison.Ordinal);

        // Every builder call in Up must be CreateTable or CreateIndex.
        var calls = BuilderCall().Matches(up).Select(m => m.Groups[1].Value).Distinct().Order().ToArray();
        Assert.Equal(["CreateIndex", "CreateTable"], calls);

        foreach (var forbidden in new[] { "DropTable", "DropColumn", "AlterColumn", "DropIndex", "Rename", "Sql(" })
        {
            Assert.DoesNotContain(forbidden, up, StringComparison.Ordinal);
        }
    }

    private static string UpMethodText()
    {
        var migrations = Path.Combine(RepoRoot(), "src", "CodebaseIntelligence.Infrastructure", "Persistence", "Migrations");
        var file = Assert.Single(Directory.GetFiles(migrations, "*_AddDocuments.cs"));
        var text = File.ReadAllText(file);

        var down = text.IndexOf("protected override void Down", StringComparison.Ordinal);
        Assert.True(down > 0, "Down method not found in the AddDocuments migration.");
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

    [GeneratedRegex(@"migrationBuilder\.CreateTable\(\s*name:\s*""([^""]+)""")]
    private static partial Regex CreateTableName();

    [GeneratedRegex(@"migrationBuilder\.(\w+)\(")]
    private static partial Regex BuilderCall();
}
