namespace CodebaseIntelligence.Application.Abstractions.Secrets;

/// <summary>
/// Local secret storage keyed by name. Values are never returned to the API or logged; only connectors read them
/// (ADR 0035).
/// </summary>
public interface ISecretStore
{
    Task SetAsync(string name, string value, CancellationToken ct);

    /// <summary>The value, or null when no secret has that name.</summary>
    Task<string?> GetAsync(string name, CancellationToken ct);

    Task<bool> ExistsAsync(string name, CancellationToken ct);

    Task<bool> DeleteAsync(string name, CancellationToken ct);
}
