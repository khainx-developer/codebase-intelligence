using System.Text.RegularExpressions;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptTestHostTests
{
    [Fact]
    public void Missing_node_gives_an_actionable_failure()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            TypeScriptTestHost.EnsureNodeToolReady("definitely-not-node-xyz", TypeScriptTestHost.ToolDirectory));
        Assert.Contains("Node.js 22", exception.Message, StringComparison.Ordinal);
        Assert.Contains("PATH", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_node_modules_gives_an_actionable_failure()
    {
        var temp = Path.Combine(Path.GetTempPath(), "ts-tool-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var exception = Assert.Throws<InvalidOperationException>(() =>
                TypeScriptTestHost.EnsureNodeToolReady("node", temp));
            Assert.Contains("npm ci", exception.Message, StringComparison.Ordinal);
            Assert.Contains("tools/typescript-analyzer", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void Ready_environment_passes()
    {
        var exception = Record.Exception(() => TypeScriptTestHost.EnsureNodeToolReady("node", TypeScriptTestHost.ToolDirectory));
        Assert.Null(exception);
    }

    [Fact]
    public void Version_parsing_rejects_old_and_accepts_supported_versions()
    {
        Assert.False(TypeScriptTestHost.IsNodeMajorVersionAccepted("v21.9.0"));
        Assert.True(TypeScriptTestHost.IsNodeMajorVersionAccepted("v22.0.0"));
        Assert.True(TypeScriptTestHost.IsNodeMajorVersionAccepted("v24.1.0"));
    }

    [Fact]
    public void No_Node_test_skips()
    {
        var directory = Path.Combine(TypeScriptTestHost.RepositoryRoot(), "tests", "CodebaseIntelligence.UnitTests", "TypeScript");
        var pattern = new Regex(@"\b(SkipUnless|Assert\.Skip)\b|\[Skip\b|\bSkip\s*=", RegexOptions.CultureInvariant);
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs"))
        {
            if (string.Equals(Path.GetFileName(file), nameof(TypeScriptTestHostTests) + ".cs", StringComparison.Ordinal))
            {
                continue;
            }

            Assert.DoesNotMatch(pattern, File.ReadAllText(file));
        }
    }
}
