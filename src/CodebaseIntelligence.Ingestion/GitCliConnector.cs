using System.Diagnostics;
using System.Text;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

public sealed class GitCliConnector(IOptions<GitOptions> gitOptions) : IGitConnector
{
    private const int BinaryProbeBytes = 8192;

    public async Task<MirrorInfo> EnsureMirrorAsync(RepositoryId repository, string location, CancellationToken ct)
    {
        var options = gitOptions.Value;
        Directory.CreateDirectory(options.MirrorRoot);
        var mirrorPath = MirrorPath(repository);
        if (Directory.Exists(mirrorPath))
        {
            var remote = NormalizeGitLocation(location);
            await RunGitAsync(
                options,
                args =>
                {
                    args.Add("--git-dir");
                    args.Add(mirrorPath);
                    args.Add("fetch");
                    args.Add("--prune");
                    args.Add(remote);
                    args.Add("+refs/*:refs/*");
                },
                ct);

            return new MirrorInfo(mirrorPath, false);
        }

        var tempPath = mirrorPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await RunGitAsync(
                options,
                args =>
                {
                    args.Add("clone");
                    args.Add("--mirror");
                    args.Add("--");
                    args.Add(NormalizeGitLocation(location));
                    args.Add(tempPath);
                },
                ct);

            Directory.Move(tempPath, mirrorPath);
        }
        catch
        {
            if (Directory.Exists(tempPath))
            {
                Directory.Delete(tempPath, recursive: true);
            }

            throw;
        }

        return new MirrorInfo(mirrorPath, true);
    }

    public async Task<string> ResolveCommitAsync(RepositoryId repository, string refOrSha, CancellationToken ct)
    {
        var options = gitOptions.Value;
        var mirrorPath = MirrorPath(repository);
        if (!Directory.Exists(mirrorPath))
        {
            throw new IngestionPermanentException("Git mirror does not exist for repository.");
        }

        try
        {
            var sha = await TryRevParseCommitAsync(options, mirrorPath, refOrSha, ct);
            if (sha is null)
            {
                throw new IngestionPermanentException($"Could not resolve ref '{refOrSha}' to a commit.");
            }

            return sha;
        }
        catch (IngestionPermanentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new IngestionPermanentException($"Could not resolve ref '{refOrSha}' to a commit.", ex);
        }
    }

    public async Task<GitTreeListing> ListFilesAsync(RepositoryId repository, string commitSha, CancellationToken ct)
    {
        var options = gitOptions.Value;
        var mirrorPath = MirrorPath(repository);
        var output = await RunGitWithInputAsync(
            options,
            input: null,
            args =>
            {
                args.Add("--git-dir");
                args.Add(mirrorPath);
                args.Add("ls-tree");
                args.Add("-r");
                args.Add("-l");
                args.Add("-z");
                args.Add("--");
                args.Add(commitSha);
            },
            binaryOutput: true,
            ct);

        var included = new List<GitTreeEntry>();
        var excluded = new List<GitExcludedEntry>();
        var blobCandidates = new List<(string Path, string BlobSha, long Size)>();

        foreach (var record in ParseLsTree(output))
        {
            if (record.Mode.StartsWith("160000", StringComparison.Ordinal))
            {
                excluded.Add(new GitExcludedEntry(record.Path, "Submodule entries are excluded."));
                continue;
            }

            if (record.Mode.StartsWith("120000", StringComparison.Ordinal))
            {
                excluded.Add(new GitExcludedEntry(record.Path, "Symlinks are excluded."));
                continue;
            }

            if (!record.Mode.StartsWith("100", StringComparison.Ordinal))
            {
                excluded.Add(new GitExcludedEntry(record.Path, "Non-blob tree entry excluded."));
                continue;
            }

            var pathReason = ExclusionRules.ReasonForPath(record.Path);
            if (pathReason is not null)
            {
                excluded.Add(new GitExcludedEntry(record.Path, pathReason));
                continue;
            }

            if (record.Size < 0)
            {
                excluded.Add(new GitExcludedEntry(record.Path, "Tree entry has no file size."));
                continue;
            }

            var sizeReason = ExclusionRules.ReasonForSize(record.Size, options.MaxFileSizeBytes);
            if (sizeReason is not null)
            {
                excluded.Add(new GitExcludedEntry(record.Path, sizeReason));
                continue;
            }

            blobCandidates.Add((record.Path, record.BlobSha, record.Size));
        }

        foreach (var batch in blobCandidates.Chunk(200))
        {
            var binaryPaths = await DetectBinaryBlobsAsync(options, mirrorPath, [.. batch.Select(b => b.BlobSha)], ct);
            foreach (var candidate in batch)
            {
                if (binaryPaths.Contains(candidate.BlobSha))
                {
                    excluded.Add(new GitExcludedEntry(candidate.Path, "Binary content detected."));
                }
                else
                {
                    included.Add(new GitTreeEntry(candidate.Path, candidate.BlobSha, candidate.Size));
                }
            }
        }

        included.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
        return new GitTreeListing(included, excluded);
    }

    public async Task<IGitCheckout> CheckoutAsync(RepositoryId repository, string commitSha, CancellationToken ct)
    {
        var options = gitOptions.Value;
        Directory.CreateDirectory(options.WorkRoot);
        var workDir = Path.Combine(options.WorkRoot, $"{repository}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        var mirrorPath = MirrorPath(repository);

        var archive = await RunGitWithInputAsync(
            options,
            input: null,
            args =>
            {
                args.Add("--git-dir");
                args.Add(mirrorPath);
                args.Add("archive");
                args.Add("--format=tar");
                args.Add(commitSha);
            },
            binaryOutput: true,
            ct);

        await ExtractTarArchive(archive, workDir, ct);
        return new GitCheckout(workDir);
    }

    private static async Task ExtractTarArchive(byte[] archive, string destination, CancellationToken ct)
    {
        var tarPath = Path.Combine(destination, ".archive.tar");
        await File.WriteAllBytesAsync(tarPath, archive, ct);
        using var process = new Process();
        process.StartInfo.FileName = "tar";
        process.StartInfo.ArgumentList.Add("xf");
        process.StartInfo.ArgumentList.Add(tarPath);
        process.StartInfo.ArgumentList.Add("-C");
        process.StartInfo.ArgumentList.Add(destination);
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.CreateNoWindow = true;
        if (!process.Start())
        {
            throw new IngestionPermanentException("Failed to start tar process for checkout.");
        }

        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0)
        {
            throw new IngestionPermanentException($"tar extraction failed with exit code {process.ExitCode}.");
        }

        File.Delete(tarPath);
    }

    private static async Task<HashSet<string>> DetectBinaryBlobsAsync(
        GitOptions options,
        string mirrorPath,
        List<string> blobShas,
        CancellationToken ct)
    {
        var binaries = new HashSet<string>(StringComparer.Ordinal);
        if (blobShas.Count == 0)
        {
            return binaries;
        }

        var input = new StringBuilder();
        foreach (var sha in blobShas)
        {
            input.Append(sha).Append('\n');
        }

        var output = await RunGitWithInputAsync(
            options,
            input.ToString(),
            args =>
            {
                args.Add("--git-dir");
                args.Add(mirrorPath);
                args.Add("cat-file");
                args.Add("--batch");
            },
            binaryOutput: true,
            ct);

        ReadOnlySpan<byte> span = output;
        var offset = 0;
        while (offset < span.Length)
        {
            var lineEnd = span.Slice(offset).IndexOf((byte)'\n');
            if (lineEnd < 0)
            {
                break;
            }

            var header = Encoding.UTF8.GetString(span.Slice(offset, lineEnd));
            offset += lineEnd + 1;
            var parts = header.Split(' ');
            if (parts.Length < 3 || !long.TryParse(parts[2], out var size))
            {
                break;
            }

            var sha = parts[0];
            var readSize = (int)Math.Min(size, BinaryProbeBytes);
            if (offset + readSize > span.Length)
            {
                readSize = span.Length - offset;
            }

            var chunk = span.Slice(offset, readSize);
            if (chunk.IndexOf((byte)0) >= 0)
            {
                binaries.Add(sha);
            }

            offset += (int)size;
            if (offset < span.Length && span[offset] == (byte)'\n')
            {
                offset++;
            }
        }

        return binaries;
    }

    internal static List<LsTreeRecord> ParseLsTree(ReadOnlyMemory<byte> output)
    {
        var records = new List<LsTreeRecord>();
        var span = output.Span;
        var index = 0;
        while (index < span.Length)
        {
            var modeEnd = span.Slice(index).IndexOf((byte)' ');
            if (modeEnd < 0)
            {
                break;
            }

            var mode = Encoding.UTF8.GetString(span.Slice(index, modeEnd));
            index += modeEnd + 1;

            var typeEnd = span.Slice(index).IndexOf((byte)' ');
            if (typeEnd < 0)
            {
                break;
            }

            var type = Encoding.UTF8.GetString(span.Slice(index, typeEnd));
            index += typeEnd + 1;

            var shaEnd = span.Slice(index).IndexOf((byte)' ');
            if (shaEnd < 0)
            {
                break;
            }

            var sha = Encoding.UTF8.GetString(span.Slice(index, shaEnd));
            index += shaEnd + 1;

            var tabIndex = span.Slice(index).IndexOf((byte)'\t');
            if (tabIndex < 0)
            {
                break;
            }

            var sizePart = Encoding.UTF8.GetString(span.Slice(index, tabIndex));
            index += tabIndex + 1;

            var pathEnd = span.Slice(index).IndexOf((byte)'\0');
            if (pathEnd < 0)
            {
                break;
            }

            var path = Encoding.UTF8.GetString(span.Slice(index, pathEnd));
            index += pathEnd + 1;

            long size = -1;
            if (type == "blob" && sizePart != "-" && !long.TryParse(sizePart, out size))
            {
                size = -1;
            }

            records.Add(new LsTreeRecord(mode, type, sha, size, path));
        }

        return records;
    }

    private string MirrorPath(RepositoryId repository) =>
        Path.Combine(gitOptions.Value.MirrorRoot, $"{repository}.git");

    private static string NormalizeGitLocation(string location)
    {
        if (Uri.TryCreate(location, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp
                || absolute.Scheme == Uri.UriSchemeHttps
                || absolute.Scheme == Uri.UriSchemeFile
                || string.Equals(absolute.Scheme, "git", StringComparison.OrdinalIgnoreCase)))
        {
            return location;
        }

        var fullPath = Path.GetFullPath(location);
        return new Uri(fullPath).AbsoluteUri;
    }

    private static async Task<string?> TryRevParseCommitAsync(
        GitOptions options,
        string mirrorPath,
        string refOrSha,
        CancellationToken ct)
    {
        var candidates = CandidateRefs(refOrSha);
        foreach (var candidate in candidates)
        {
            try
            {
                var sha = await RunGitAsync(
                    options,
                    args =>
                    {
                        args.Add("--git-dir");
                        args.Add(mirrorPath);
                        args.Add("rev-parse");
                        args.Add("--verify");
                        if (candidate.StartsWith('-'))
                        {
                            args.Add("--end-of-options");
                        }

                        args.Add(candidate);
                    },
                    ct);

                sha = sha.Trim();
                if (sha.Length == 40)
                {
                    return sha.ToLowerInvariant();
                }
            }
            catch (IngestionPermanentException)
            {
                throw;
            }
            catch (InvalidOperationException)
            {
                // Try the next ref form.
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateRefs(string refOrSha)
    {
        yield return refOrSha + "^{commit}";
        if (!refOrSha.Contains('/') && !LooksLikeObjectId(refOrSha))
        {
            yield return $"refs/heads/{refOrSha}^{{commit}}";
        }
    }

    private static bool LooksLikeObjectId(string value) =>
        value.Length is 40 or 64 && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static Task<string> RunGitAsync(
        GitOptions options,
        Action<IList<string>> configureArgs,
        CancellationToken ct) =>
        RunGitTextAsync(options, input: null, configureArgs, ct);

    private static async Task<string> RunGitTextAsync(
        GitOptions options,
        string? input,
        Action<IList<string>> configureArgs,
        CancellationToken ct)
    {
        var bytes = await RunGitWithInputAsync(options, input, configureArgs, binaryOutput: true, ct);
        return Encoding.UTF8.GetString(bytes);
    }

    private static async Task<byte[]> RunGitWithInputAsync(
        GitOptions options,
        string? input,
        Action<IList<string>> configureArgs,
        bool binaryOutput,
        CancellationToken ct)
    {
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = options.GitExecutable;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.RedirectStandardInput = input is not null;
            process.StartInfo.CreateNoWindow = true;
            process.StartInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
            process.StartInfo.Environment["GIT_ALLOW_PROTOCOL"] = "file:http:https:git";

            configureArgs(process.StartInfo.ArgumentList);

            if (!process.Start())
            {
                throw new IngestionPermanentException("Failed to start git process.");
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(options.ProcessTimeout);

            // Drain stdout and stderr before writing stdin. A process such as `cat-file --batch` writes
            // output while it reads input; writing everything first deadlocks once both pipes are full.
            var stdoutTask = binaryOutput
                ? ReadAllBytesAsync(process.StandardOutput.BaseStream, linked.Token)
                : null;
            var stderrTask = process.StandardError.ReadToEndAsync(linked.Token);

            try
            {
                if (input is not null)
                {
                    await process.StandardInput.WriteAsync(input.AsMemory(), linked.Token);
                    process.StandardInput.Close();
                }

                await process.WaitForExitAsync(linked.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                TryKillTree(process);
                throw new TimeoutException("Git process timed out.");
            }

            var stderr = await stderrTask;
            if (process.ExitCode != 0)
            {
                if (stderr.Contains("not a git repository", StringComparison.OrdinalIgnoreCase)
                    || stderr.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                    || stderr.Contains("Could not read", StringComparison.OrdinalIgnoreCase))
                {
                    throw new IngestionPermanentException($"Git failed: {stderr.Trim()}");
                }

                throw new InvalidOperationException($"Git failed (exit {process.ExitCode}): {stderr.Trim()}");
            }

            return await stdoutTask!;
        }
        catch (IngestionPermanentException)
        {
            throw;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new IngestionPermanentException("Git executable is not available.", ex);
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        return ms.ToArray();
    }

    private static void TryKillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    internal readonly record struct LsTreeRecord(string Mode, string Type, string BlobSha, long Size, string Path);

    private sealed class GitCheckout(string rootPath) : IGitCheckout
    {
        public string RootPath { get; } = rootPath;

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
