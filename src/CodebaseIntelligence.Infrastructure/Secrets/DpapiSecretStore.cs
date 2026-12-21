using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Infrastructure.Secrets;

/// <summary>
/// Secrets in one file, each value protected with Windows DPAPI for the current user (ADR 0035). The file is
/// unreadable to other Windows accounts and useless when copied to another machine. Values are never logged.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DpapiSecretStore : ISecretStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DpapiSecretStore(IOptions<SecretStoreOptions> options)
    {
        var root = Path.GetFullPath(options.Value.RootPath);
        Directory.CreateDirectory(root);
        _path = Path.Combine(root, "secrets.json");
    }

    public async Task SetAsync(string name, string value, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(value);
        await _gate.WaitAsync(ct);
        try
        {
            var entries = await ReadAsync(ct);
            entries[name] = Protect(value);
            await WriteAsync(entries, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> GetAsync(string name, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var entries = await ReadAsync(ct);
            return entries.TryGetValue(name, out var blob) ? Unprotect(blob) : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ExistsAsync(string name, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return (await ReadAsync(ct)).ContainsKey(name);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string name, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var entries = await ReadAsync(ct);
            if (!entries.Remove(name))
            {
                return false;
            }

            await WriteAsync(entries, ct);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, string>> ReadAsync(CancellationToken ct)
    {
        if (!File.Exists(_path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        await using var stream = File.OpenRead(_path);
        return await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(stream, cancellationToken: ct)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    private async Task WriteAsync(Dictionary<string, string> entries, CancellationToken ct)
    {
        // Write beside the target and move over it, so a crash never leaves a half-written secret file.
        var temp = _path + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, entries, JsonOptions, ct);
        }

        File.Move(temp, _path, overwrite: true);
    }

    public void Dispose() => _gate.Dispose();

    private static string Protect(string value)
    {
        RequireWindows();
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), optionalEntropy: null, DataProtectionScope.CurrentUser));
    }

    private static string Unprotect(string blob)
    {
        RequireWindows();
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(blob), optionalEntropy: null, DataProtectionScope.CurrentUser));
    }

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The Jira secret store uses Windows DPAPI and runs only on Windows (ADR 0035).");
        }
    }
}
