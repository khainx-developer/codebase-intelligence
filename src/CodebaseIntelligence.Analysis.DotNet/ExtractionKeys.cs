using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Natural keys for entities that are not Roslyn symbols. Roslyn symbols use their documentation comment ID (ADR 0004).
/// The prefixes keep these key spaces apart from documentation IDs, which start with a single letter and a colon.
/// </summary>
internal static class ExtractionKeys
{
    public static string Project(string relativePath) => "project:" + relativePath;

    /// <summary>A project referenced from this repository that is not part of its scan (for example a sibling repository).</summary>
    public static string ProjectFile(string relativePath) => "project-file:" + relativePath;

    /// <summary>NuGet ids are case-insensitive, so the key is lower-cased while the symbol keeps the written name.</summary>
    public static string Package(string name) => "package:" + name.ToLowerInvariant();
}

internal static class RepositoryPaths
{
    private static readonly HashSet<string> ExcludedSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        "bin",
        "obj",
        "node_modules",
    };

    public static string Relative(string rootPath, string fullPath) =>
        DeterministicId.NormalizePath(Path.GetRelativePath(rootPath, fullPath));

    public static bool IsInside(string relativePath) =>
        !Path.IsPathRooted(relativePath) && relativePath != ".." && !relativePath.StartsWith("../", StringComparison.Ordinal);

    public static bool IsExcluded(string relativePath) =>
        relativePath.Split('/').Any(ExcludedSegments.Contains);
}
