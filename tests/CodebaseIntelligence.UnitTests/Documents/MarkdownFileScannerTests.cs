using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Connectors.Documents;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class MarkdownFileScannerTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ci-scanner-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly List<string> _directoryLinks = [];

    public MarkdownFileScannerTests()
    {
        _root = Path.Combine(_temp, "root");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        // Recursive delete throws on a junction, so unlink the directory links first; the targets are removed with _temp.
        foreach (var link in _directoryLinks.Where(Directory.Exists))
        {
            Directory.Delete(link, recursive: false);
        }

        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private string Write(string relativePath, string content = "# x")
    {
        var full = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private DocumentOptions Options(params string[] paths) => new()
    {
        RepositoryRoot = _root,
        Paths = [.. paths],
    };

    private static string[] SourcePaths(ScanResult result) => [.. result.Files.Select(f => f.SourcePath)];

    [Fact]
    public void Missing_root_returns_empty_result_without_throwing()
    {
        var options = new DocumentOptions { RepositoryRoot = Path.Combine(_temp, "does-not-exist"), Paths = ["docs"] };

        var result = new MarkdownFileScanner().Scan(options);

        Assert.Empty(result.Files);
        Assert.Empty(result.SkippedOversizePaths);
    }

    [Fact]
    public void Missing_configured_path_returns_empty_result_without_throwing()
    {
        Write("a.md");

        var result = new MarkdownFileScanner().Scan(Options("missing", "also/missing.md"));

        Assert.Empty(result.Files);
        Assert.Empty(result.SkippedOversizePaths);
    }

    [Fact]
    public void Scans_recursively_and_matches_only_md()
    {
        Write("a.md");
        Write("sub/b.md");
        Write("sub/deep/c.MD");
        Write("sub/d.txt");
        Write("sub/e.markdown");
        Write("sub/f.md.bak");

        var result = new MarkdownFileScanner().Scan(Options("."));

        Assert.Equal(["a.md", "sub/b.md", "sub/deep/c.MD"], SourcePaths(result));
        Assert.Empty(result.SkippedOversizePaths);
    }

    [Fact]
    public void Skips_git_node_modules_hidden_directories_and_reparse_points()
    {
        Write("docs/keep.md");
        Write(".git/in-git.md");
        Write("node_modules/pkg/readme.md");
        Write(".hidden/in-hidden.md");
        Write("docs/node_modules/nested.md");

        var scanner = new MarkdownFileScanner();
        Assert.Equal(["docs/keep.md"], SourcePaths(scanner.Scan(Options("."))));

        var hiddenFile = Write("docs/hidden-file.md");
        Write("docs/hidden-dir/in-hidden-dir.md");
        var hiddenDir = Path.Combine(_root, "docs", "hidden-dir");
        File.SetAttributes(hiddenFile, File.GetAttributes(hiddenFile) | FileAttributes.Hidden);
        File.SetAttributes(hiddenDir, File.GetAttributes(hiddenDir) | FileAttributes.Hidden);
        if (!File.GetAttributes(hiddenFile).HasFlag(FileAttributes.Hidden) || !File.GetAttributes(hiddenDir).HasFlag(FileAttributes.Hidden))
        {
            Assert.Skip("This file system cannot set FileAttributes.Hidden; dot-directory, .git and node_modules rules were verified.");
        }

        Assert.Equal(["docs/keep.md"], SourcePaths(scanner.Scan(Options("."))));

        var outside = Path.Combine(_temp, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "outside.md"), "# outside");
        var linkedDir = Path.Combine(_root, "docs", "linked-dir");
        var linkedFile = Path.Combine(_root, "docs", "linked-file.md");

        _directoryLinks.Add(linkedDir);
        if (!TryCreateDirectoryLink(linkedDir, outside, out var dirLinkError))
        {
            Assert.Skip($"Cannot create a directory symlink or junction on this machine ({dirLinkError}); the reparse-point rule was not verified.");
        }

        Assert.Equal(["docs/keep.md"], SourcePaths(scanner.Scan(Options("."))));
        Assert.Empty(scanner.Scan(Options("docs/linked-dir")).Files);

        try
        {
            File.CreateSymbolicLink(linkedFile, Path.Combine(outside, "outside.md"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip($"Directory link rule verified, but a file symlink cannot be created on this machine ({ex.GetType().Name}); the file reparse-point rule was not verified.");
        }

        Assert.Equal(["docs/keep.md"], SourcePaths(scanner.Scan(Options("."))));
        Assert.Empty(scanner.Scan(Options("docs/linked-file.md")).Files);
    }

    // Windows needs a privilege for symlinks but not for junctions, which are reparse points too.
    private static bool TryCreateDirectoryLink(string link, string target, out string error)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
        }

        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var startInfo = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("/c");
        startInfo.ArgumentList.Add("mklink");
        startInfo.ArgumentList.Add("/J");
        startInfo.ArgumentList.Add(link);
        startInfo.ArgumentList.Add(target);

        using var process = System.Diagnostics.Process.Start(startInfo)!;
        process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0 && Directory.Exists(link))
        {
            error = "";
            return true;
        }

        error += $"; junction fallback failed: {stderr.Trim()}";
        return false;
    }

    [Fact]
    public void A_configured_path_may_be_a_single_md_file_and_overlaps_are_deduplicated()
    {
        Write("docs/a.md");
        Write("docs/sub/b.md");
        Write("other/c.md");

        var scanner = new MarkdownFileScanner();

        Assert.Equal(["docs/a.md"], SourcePaths(scanner.Scan(Options("docs/a.md"))));
        Assert.Empty(scanner.Scan(Options("other/missing.txt")).Files);

        var overlapping = scanner.Scan(Options("docs/a.md", "docs", "docs/sub", "docs/sub/b.md", "docs"));
        Assert.Equal(["docs/a.md", "docs/sub/b.md"], SourcePaths(overlapping));
    }

    [Fact]
    public void Oversize_file_is_listed_as_skipped_and_not_read()
    {
        var small = Write("small.md", "12345");
        Write("big.md", new string('x', 20));

        var options = Options(".");
        options.MaxFileBytes = 10;
        var result = new MarkdownFileScanner().Scan(options);

        var file = Assert.Single(result.Files);
        Assert.Equal("small.md", file.SourcePath);
        Assert.Equal(small, file.FullPath);
        Assert.Equal(5, file.Length);
        Assert.Equal(["big.md"], result.SkippedOversizePaths);
    }

    [Fact]
    public void Exceeding_max_files_throws()
    {
        Write("a.md");
        Write("b.md");
        Write("c.md");

        var scanner = new MarkdownFileScanner();

        var atLimit = Options(".");
        atLimit.MaxFilesPerRun = 3;
        Assert.Equal(3, scanner.Scan(atLimit).Files.Count);

        var overLimit = Options(".");
        overLimit.MaxFilesPerRun = 2;
        Assert.Throws<DocumentIngestionException>(() => scanner.Scan(overLimit));

        // An oversize file is not read but still counts as a matched file.
        Write("d-big.md", new string('x', 20));
        var withOversize = Options(".");
        withOversize.MaxFileBytes = 10;
        withOversize.MaxFilesPerRun = 3;
        Assert.Throws<DocumentIngestionException>(() => scanner.Scan(withOversize));
    }

    [Fact]
    public void Exceeding_max_total_bytes_throws()
    {
        Write("a.md", new string('a', 10));
        Write("b.md", new string('b', 10));
        Write("c.md", new string('c', 10));

        var scanner = new MarkdownFileScanner();

        var atLimit = Options(".");
        atLimit.MaxTotalBytes = 30;
        Assert.Equal(3, scanner.Scan(atLimit).Files.Count);

        var overLimit = Options(".");
        overLimit.MaxTotalBytes = 29;
        Assert.Throws<DocumentIngestionException>(() => scanner.Scan(overLimit));

        // Oversize files are never read, so their size does not count toward the total.
        Write("d-big.md", new string('x', 500));
        var withOversize = Options(".");
        withOversize.MaxFileBytes = 10;
        withOversize.MaxTotalBytes = 30;
        var result = scanner.Scan(withOversize);
        Assert.Equal(3, result.Files.Count);
        Assert.Equal(["d-big.md"], result.SkippedOversizePaths);
    }

    [Fact]
    public void Source_paths_use_forward_slashes_relative_to_root()
    {
        Write("docs/guide/a.md");
        Write("docs/guide/deep/b.md");

        var scanner = new MarkdownFileScanner();

        var fromDocs = scanner.Scan(Options("docs"));
        Assert.Equal(["docs/guide/a.md", "docs/guide/deep/b.md"], SourcePaths(fromDocs));

        var fromGuide = scanner.Scan(Options("docs/guide"));
        Assert.Equal(["docs/guide/a.md", "docs/guide/deep/b.md"], SourcePaths(fromGuide));

        Assert.All(fromDocs.Files, f => Assert.DoesNotContain('\\', f.SourcePath));
        Assert.All(fromDocs.Files, f => Assert.False(Path.IsPathRooted(f.SourcePath)));
        Assert.All(fromDocs.Files, f => Assert.Equal(Path.Combine(_root, f.SourcePath.Replace('/', Path.DirectorySeparatorChar)), f.FullPath));
    }
}
