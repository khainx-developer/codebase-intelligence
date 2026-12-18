using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Documents;

internal sealed class DocumentOptionsValidator : IValidateOptions<DocumentOptions>
{
    public ValidateOptionsResult Validate(string? name, DocumentOptions options)
    {
        // A disabled connector must not stop hosts that do not use documents from starting.
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (!Guid.TryParse(options.WorkspaceId, out var workspace) || workspace == Guid.Empty)
        {
            failures.Add("Documents:WorkspaceId must be a non-empty GUID.");
        }

        if (!Guid.TryParse(options.RepositoryId, out var repository) || repository == Guid.Empty)
        {
            failures.Add("Documents:RepositoryId must be a non-empty GUID.");
        }

        var rootUsable = !string.IsNullOrWhiteSpace(options.RepositoryRoot)
            && Path.IsPathRooted(options.RepositoryRoot)
            && Directory.Exists(options.RepositoryRoot);
        if (!rootUsable)
        {
            failures.Add("Documents:RepositoryRoot must be an absolute path to an existing directory.");
        }

        if (options.Paths.Count == 0)
        {
            failures.Add("Documents:Paths must list at least one path.");
        }

        for (var i = 0; i < options.Paths.Count; i++)
        {
            ValidatePath(i, options.Paths[i], rootUsable ? options.RepositoryRoot : null, failures);
        }

        if (options.MaxFileBytes <= 0)
        {
            failures.Add("Documents:MaxFileBytes must be greater than 0.");
        }

        if (options.MaxFilesPerRun <= 0)
        {
            failures.Add("Documents:MaxFilesPerRun must be greater than 0.");
        }

        if (options.MaxTotalBytes <= 0)
        {
            failures.Add("Documents:MaxTotalBytes must be greater than 0.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidatePath(int index, string path, string? root, List<string> failures)
    {
        var label = $"Documents:Paths:{index}";

        if (string.IsNullOrWhiteSpace(path))
        {
            failures.Add($"{label} must not be blank.");
            return;
        }

        if (Path.IsPathRooted(path))
        {
            failures.Add($"{label} must be relative to Documents:RepositoryRoot.");
            return;
        }

        // Trim because Windows drops trailing spaces from a segment, so ".. " would otherwise slip past an exact match.
        if (path.Split('/', '\\').Any(segment => segment.Trim() == ".."))
        {
            failures.Add($"{label} must not contain '..' segments.");
            return;
        }

        if (root is null)
        {
            return;
        }

        var full = Path.GetFullPath(Path.Combine(root, path));
        if (!IsInside(root, full))
        {
            failures.Add($"{label} must stay inside Documents:RepositoryRoot.");
            return;
        }

        if (!File.Exists(full) && !Directory.Exists(full))
        {
            failures.Add($"{label} does not exist under Documents:RepositoryRoot.");
        }
    }

    internal static bool IsInside(string root, string fullPath)
    {
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (string.Equals(fullPath, rootFull, comparison))
        {
            return true;
        }

        // The trailing separator keeps "/data/docs-evil" from matching the root "/data/docs".
        return fullPath.StartsWith(rootFull + Path.DirectorySeparatorChar, comparison)
            || fullPath.StartsWith(rootFull + Path.AltDirectorySeparatorChar, comparison);
    }
}
