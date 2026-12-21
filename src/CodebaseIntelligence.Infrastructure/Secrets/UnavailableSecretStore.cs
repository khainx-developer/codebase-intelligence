using CodebaseIntelligence.Application.Abstractions.Secrets;

namespace CodebaseIntelligence.Infrastructure.Secrets;

/// <summary>Registered on hosts without DPAPI, so the app still starts and Jira secret operations fail with a clear reason.</summary>
internal sealed class UnavailableSecretStore : ISecretStore
{
    private const string Message = "Jira secrets need the Windows DPAPI secret store (ADR 0035); this host is not Windows.";

    public Task SetAsync(string name, string value, CancellationToken ct) => throw new PlatformNotSupportedException(Message);

    public Task<string?> GetAsync(string name, CancellationToken ct) => throw new PlatformNotSupportedException(Message);

    public Task<bool> ExistsAsync(string name, CancellationToken ct) => throw new PlatformNotSupportedException(Message);

    public Task<bool> DeleteAsync(string name, CancellationToken ct) => throw new PlatformNotSupportedException(Message);
}
