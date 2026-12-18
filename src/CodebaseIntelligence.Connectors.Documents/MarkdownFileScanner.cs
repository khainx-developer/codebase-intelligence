using System.Diagnostics.CodeAnalysis;
using CodebaseIntelligence.Application.Abstractions.Documents;

namespace CodebaseIntelligence.Connectors.Documents;

internal sealed record ScannedFile(string SourcePath, string FullPath, long Length);

internal sealed record ScanResult(IReadOnlyList<ScannedFile> Files, IReadOnlyList<string> SkippedOversizePaths);

internal sealed class MarkdownFileScanner
{
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Registered as a singleton and injected into DocumentIngestionService per the plan's Shape.")]
    public ScanResult Scan(DocumentOptions options)
    {
        var root = Path.GetFullPath(options.RepositoryRoot);
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        // Keyed by full path so overlapping configured paths list a file once.
        var matched = new Dictionary<string, ScannedFile>(pathComparer);
        var oversize = new Dictionary<string, string>(pathComparer);
        long readBytes = 0;

        foreach (var configured in options.Paths)
        {
            var start = Path.GetFullPath(Path.Combine(root, configured));

            if (Directory.Exists(start))
            {
                var directory = new DirectoryInfo(start);
                if (!IsReparsePoint(directory))
                {
                    ScanDirectory(directory);
                }
            }
            else if (File.Exists(start))
            {
                Consider(new FileInfo(start));
            }
        }

        var files = matched.Values.OrderBy(f => f.SourcePath, StringComparer.Ordinal).ToList();
        var skipped = oversize.Values.OrderBy(p => p, StringComparer.Ordinal).ToList();
        return new ScanResult(files, skipped);

        void ScanDirectory(DirectoryInfo top)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(top);

            while (pending.Count > 0)
            {
                foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
                {
                    if (entry is DirectoryInfo child)
                    {
                        if (!IsSkippedDirectory(child))
                        {
                            pending.Push(child);
                        }
                    }
                    else if (entry is FileInfo file)
                    {
                        Consider(file);
                    }
                }
            }
        }

        void Consider(FileInfo file)
        {
            if (!file.Extension.Equals(".md", StringComparison.OrdinalIgnoreCase)
                || IsReparsePoint(file)
                || file.Attributes.HasFlag(FileAttributes.Hidden))
            {
                return;
            }

            var full = file.FullName;
            if (matched.ContainsKey(full) || oversize.ContainsKey(full))
            {
                return;
            }

            var sourcePath = Path.GetRelativePath(root, full).Replace(Path.DirectorySeparatorChar, '/');

            // Oversize files still count toward the file limit: they are seen, just not read.
            if (matched.Count + oversize.Count + 1 > options.MaxFilesPerRun)
            {
                throw new DocumentIngestionException(
                    $"More than {options.MaxFilesPerRun} Markdown files matched; raise Documents:MaxFilesPerRun or narrow Documents:Paths.");
            }

            if (file.Length > options.MaxFileBytes)
            {
                oversize[full] = sourcePath;
                return;
            }

            readBytes += file.Length;
            if (readBytes > options.MaxTotalBytes)
            {
                throw new DocumentIngestionException(
                    $"The Markdown files to read exceed {options.MaxTotalBytes} bytes in total; raise Documents:MaxTotalBytes or narrow Documents:Paths.");
            }

            matched[full] = new ScannedFile(sourcePath, full, file.Length);
        }
    }

    // A name starting with '.' also covers .git.
    private static bool IsSkippedDirectory(DirectoryInfo directory) =>
        directory.Name.StartsWith('.')
        || directory.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
        || directory.Attributes.HasFlag(FileAttributes.Hidden)
        || IsReparsePoint(directory);

    private static bool IsReparsePoint(FileSystemInfo info) => info.Attributes.HasFlag(FileAttributes.ReparsePoint);
}
