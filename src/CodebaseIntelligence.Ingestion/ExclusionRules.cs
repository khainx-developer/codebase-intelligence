namespace CodebaseIntelligence.Ingestion;

internal static class ExclusionRules
{
    private static readonly HashSet<string> ExcludedSegments = new(StringComparer.Ordinal)
    {
        ".git",
        "bin",
        "obj",
        "node_modules",
    };

    public static string? ReasonForPath(string path)
    {
        var normalized = path.Replace('\\', '/').Trim('/');
        foreach (var segment in normalized.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ExcludedSegments.Contains(segment))
            {
                return $"Excluded directory segment '{segment}'.";
            }
        }

        return null;
    }

    public static string? ReasonForSize(long size, long max) =>
        size > max ? $"File size {size} exceeds limit {max}." : null;
}
