using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Analysis.TypeScript;

internal sealed class NodeProcessRunner(IOptions<TypeScriptAnalyzerOptions> options, ILogger<NodeProcessRunner> logger)
{
    private const int ReadChunkSize = 64 * 1024;
    private const int MaxStderrBytes = 8 * 1024;

    public async Task<NodeRunResult> RunAsync(string rootPath, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var scriptPath = TypeScriptAnalyzerOptionsValidator.ResolveScriptPath(settings);

        var startInfo = new ProcessStartInfo
        {
            FileName = settings.NodePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add(rootPath);

        foreach (var key in AllowedEnvironmentKeys)
        {
            var value = Environment.GetEnvironmentVariable(key);
            if (value is not null)
            {
                startInfo.Environment[key] = value;
            }
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

        try
        {
            if (!process.Start())
            {
                return new NodeRunResult(NodeRunOutcome.NodeNotFound, null, null, settings.NodePath);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return new NodeRunResult(NodeRunOutcome.NodeNotFound, null, null, settings.NodePath);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(settings.Timeout);

        try
        {
            var stdoutTask = ReadStdoutAsync(process, settings.MaxOutputBytes, timeoutCts.Token);
            var stderrTask = ReadStderrAsync(process, timeoutCts.Token);
            var exitTask = process.WaitForExitAsync(timeoutCts.Token);

            var stdout = await stdoutTask.ConfigureAwait(false);
            if (stdout.Outcome == NodeRunOutcome.OutputTooLarge)
            {
                TryKill(process);
                await WaitForExitQuietAsync(process).ConfigureAwait(false);
                return new NodeRunResult(NodeRunOutcome.OutputTooLarge, null, null, null);
            }

            await Task.WhenAll(stderrTask, exitTask).ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            if (stderr.Length > 0)
            {
                logger.LogWarning("TypeScript analyzer stderr tail: {StderrTail}", stderr);
            }

            if (process.ExitCode != 0)
            {
                return new NodeRunResult(NodeRunOutcome.NonZeroExit, stdout.Stdout, process.ExitCode, stderr);
            }

            return new NodeRunResult(NodeRunOutcome.Completed, stdout.Stdout, process.ExitCode, stderr);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            await WaitForExitQuietAsync(process).ConfigureAwait(false);
            return new NodeRunResult(NodeRunOutcome.TimedOut, null, null, null);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            await WaitForExitQuietAsync(process).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<(NodeRunOutcome Outcome, byte[]? Stdout)> ReadStdoutAsync(Process process, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        var buffer = new byte[ReadChunkSize];
        var limit = maxBytes + ReadChunkSize;

        while (true)
        {
            var read = await process.StandardOutput.BaseStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (stream.Length + read > limit)
            {
                return (NodeRunOutcome.OutputTooLarge, null);
            }

            await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return (NodeRunOutcome.Completed, stream.ToArray());
    }

    private static async Task<string> ReadStderrAsync(Process process, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        var buffer = new byte[ReadChunkSize];
        while (true)
        {
            var read = await process.StandardError.BaseStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            var remaining = MaxStderrBytes - (int)stream.Length;
            if (remaining <= 0)
            {
                continue;
            }

            await stream.WriteAsync(buffer.AsMemory(0, Math.Min(read, remaining)), cancellationToken).ConfigureAwait(false);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static async Task WaitForExitQuietAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static readonly string[] AllowedEnvironmentKeys =
    [
        "PATH",
        "PATHEXT",
        "SystemRoot",
        "WINDIR",
        "HOME",
        "USERPROFILE",
        "HOMEDRIVE",
        "HOMEPATH",
        "TEMP",
        "TMP",
        "APPDATA",
        "LOCALAPPDATA",
    ];
}
