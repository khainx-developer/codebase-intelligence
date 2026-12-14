using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CodebaseIntelligence.Analysis.TypeScript;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.TypeScript;

internal static class TypeScriptTestHost
{
    private static readonly Lazy<bool> DefaultEnvironmentReady = new(() =>
    {
        EnsureNodeToolReady("node", ToolDirectory);
        return true;
    });

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CodebaseIntelligence.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test binaries.");
    }

    public static string ToolDirectory => Path.Combine(RepositoryRoot(), "tools", "typescript-analyzer");

    public static string SampleRoot() =>
        Path.Combine(RepositoryRoot(), "tests", "CodebaseIntelligence.UnitTests", "Fixtures", "TypeScript", "Sample");

    public static string StubPath(string fileName) =>
        Path.Combine(RepositoryRoot(), "tests", "CodebaseIntelligence.UnitTests", "Fixtures", "TypeScript", "Stubs", fileName);

    public static void EnsureNodeToolReady()
    {
        _ = DefaultEnvironmentReady.Value;
    }

    internal static void EnsureNodeToolReady(string nodePath, string toolDirectory)
    {
        if (!TryRunNodeVersion(nodePath, out var versionOutput))
        {
            throw new InvalidOperationException(
                $"Node.js 22 or later was not found ('{nodePath}'). Install Node.js 22+ and put it on PATH.");
        }

        if (!TryParseNodeMajorVersion(versionOutput, out var major) || major < 22)
        {
            throw new InvalidOperationException(
                $"Node.js {versionOutput.Trim()} is too old; Node.js 22 or later is required.");
        }

        if (!File.Exists(Path.Combine(toolDirectory, "node_modules", "typescript", "package.json")))
        {
            throw new InvalidOperationException(
                "TypeScript analyzer dependencies are missing. Run 'npm ci' in tools/typescript-analyzer (Node.js 22+ required).");
        }
    }

    internal static bool TryParseNodeMajorVersion(string versionOutput, out int major)
    {
        major = 0;
        var trimmed = versionOutput.Trim();
        if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[1..];
        }

        var dot = trimmed.IndexOf('.');
        var first = dot >= 0 ? trimmed[..dot] : trimmed;
        return int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out major);
    }

    internal static bool IsNodeMajorVersionAccepted(string versionOutput) =>
        TryParseNodeMajorVersion(versionOutput, out var major) && major >= 22;

    public static TypeScriptCodeAnalyzer CreateAnalyzer(Action<TypeScriptAnalyzerOptions>? configure = null)
    {
        EnsureNodeToolReady();
        var options = new TypeScriptAnalyzerOptions { ToolDirectory = ToolDirectory };
        configure?.Invoke(options);
        var wrapped = Options.Create(options);
        return new TypeScriptCodeAnalyzer(
            new NodeProcessRunner(wrapped, NullLogger<NodeProcessRunner>.Instance),
            wrapped,
            NullLogger<TypeScriptCodeAnalyzer>.Instance);
    }

    private static bool TryRunNodeVersion(string nodePath, out string versionOutput)
    {
        versionOutput = string.Empty;
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = nodePath,
                    Arguments = "--version",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                },
            };
            if (!process.Start())
            {
                return false;
            }

            if (!process.WaitForExit(TimeSpan.FromSeconds(5)))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                return false;
            }

            if (process.ExitCode != 0)
            {
                return false;
            }

            versionOutput = process.StandardOutput.ReadToEnd();
            return !string.IsNullOrWhiteSpace(versionOutput);
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
