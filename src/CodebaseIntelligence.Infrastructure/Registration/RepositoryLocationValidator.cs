namespace CodebaseIntelligence.Infrastructure.Registration;

internal static class RepositoryLocationValidator
{
    public static string? Validate(string location, IReadOnlyList<string> allowedRoots)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return "Location is required.";
        }

        var trimmed = location.Trim();

        if (trimmed.StartsWith('-'))
        {
            return "Location must not start with '-'.";
        }

        if (trimmed.StartsWith("ext::", StringComparison.OrdinalIgnoreCase))
        {
            return "ext:: locations are not allowed.";
        }

        if (trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            return "file:// URLs are not allowed; use an absolute local path.";
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme is "http" or "https" or "git"))
        {
            return null;
        }

        if (!Path.IsPathRooted(trimmed) || trimmed.Contains(':'))
        {
            if (trimmed.Contains(':') && !trimmed.StartsWith('/') && !Path.IsPathRooted(trimmed))
            {
                return "SCP-style host:path locations are not allowed.";
            }

            if (!Path.IsPathRooted(trimmed))
            {
                return "Local paths must be absolute.";
            }
        }

        var fullPath = Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var root in allowedRoots)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            var normalizedRoot = Path.GetFullPath(root.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var boundary = normalizedRoot + Path.DirectorySeparatorChar;
            if (fullPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase)
                || fullPath.StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return "Local path is not under an allowed root.";
    }
}
