using System.Diagnostics;

namespace CodebaseIntelligence.IntegrationTests.Support;

public sealed class GitFixtureRepo : IDisposable
{
    public const string DefaultBranch = "main";

    private readonly string _path;
    private readonly Dictionary<string, string> _env;

    public GitFixtureRepo(string? parentDirectory = null)
    {
        _path = System.IO.Path.Combine(parentDirectory ?? System.IO.Path.GetTempPath(), "ci-git-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_path);
        _env = new Dictionary<string, string>
        {
            ["GIT_CONFIG_GLOBAL"] = "NUL",
            ["GIT_CONFIG_NOSYSTEM"] = "1",
        };

        Run("init", "-b", DefaultBranch);
        Run("config", "user.email", "fixture@test.invalid");
        Run("config", "user.name", "Fixture");
        Run("config", "core.autocrlf", "false");
    }

    public string Path => _path;

    public void Write(string relativePath, string content)
    {
        var full = System.IO.Path.Combine(_path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        var dir = System.IO.Path.GetDirectoryName(full);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(full, content);
        Run("add", "--", relativePath);
    }

    public string Commit(string message)
    {
        Run("commit", "-m", message);
        return RunOutput("rev-parse", "HEAD").Trim().ToLowerInvariant();
    }

    public void Delete(string relativePath)
    {
        var full = System.IO.Path.Combine(_path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (File.Exists(full))
        {
            File.Delete(full);
        }
        else if (Directory.Exists(full))
        {
            Directory.Delete(full, recursive: true);
        }

        Run("add", "-A");
    }

    public string RevParse(string rev) => RunOutput("rev-parse", rev).Trim().ToLowerInvariant();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_path, recursive: true);
        }
        catch
        {
            // best effort
        }
    }

    private void Run(params string[] args)
    {
        using var process = Start(args);
        _ = Drain(process);
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} failed");
        }
    }

    private string RunOutput(params string[] args)
    {
        using var process = Start(args);
        var output = Drain(process);
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)} failed");
        }

        return output;
    }

    // Reads stderr concurrently so a verbose git command (e.g. commit of many files) cannot block on a full pipe.
    private static string Drain(Process process)
    {
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        stderr.GetAwaiter().GetResult();
        return stdout;
    }

    private Process Start(string[] args)
    {
        var process = new Process
        {
            StartInfo =
            {
                FileName = "git",
                WorkingDirectory = _path,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };

        foreach (var pair in _env)
        {
            process.StartInfo.Environment[pair.Key] = pair.Value;
        }

        process.StartInfo.ArgumentList.Add("-C");
        process.StartInfo.ArgumentList.Add(_path);
        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.Start();
        return process;
    }
}
