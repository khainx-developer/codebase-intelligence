namespace CodebaseIntelligence.Analysis.DotNet;

internal sealed record DiscoveredProject(string FullPath, string RelativePath);

/// <summary>
/// Finds <c>.csproj</c> files directly, not through a solution: a repository without a solution still gets analyzed,
/// and one broken project cannot hide the others.
/// </summary>
internal static class ProjectDiscovery
{
    public static IReadOnlyList<DiscoveredProject> FindProjects(string rootPath)
    {
        var found = new List<DiscoveredProject>();
        var pending = new Stack<string>();
        pending.Push(rootPath);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var file in Directory.EnumerateFiles(directory, "*.csproj"))
            {
                var fullPath = Path.GetFullPath(file);
                found.Add(new DiscoveredProject(fullPath, RepositoryPaths.Relative(rootPath, fullPath)));
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                if (!RepositoryPaths.IsExcluded(Path.GetFileName(child)))
                {
                    pending.Push(child);
                }
            }
        }

        return found.OrderBy(p => p.RelativePath, StringComparer.Ordinal).ToList();
    }
}
