using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Access;

public enum ApiKeyKind
{
    Admin,
    Workspace,
}

public sealed record ApiKeyPrincipal(ApiKeyKind Kind, WorkspaceId? WorkspaceId, ApiKeyId? KeyId);

public sealed record CreatedApiKey(
    ApiKeyId Id,
    WorkspaceId WorkspaceId,
    string Name,
    string Prefix,
    string Secret,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt);

public sealed record ApiKeyDto(
    ApiKeyId Id,
    WorkspaceId WorkspaceId,
    string Name,
    string Prefix,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt);

public interface IApiKeyService
{
    Task<ApiKeyPrincipal?> AuthenticateAsync(string presentedKey, CancellationToken ct);

    Task<ServiceResult<CreatedApiKey>> CreateAsync(WorkspaceId ws, string name, DateTimeOffset? expiresAt, CancellationToken ct);

    Task<ServiceResult<IReadOnlyList<ApiKeyDto>>> ListAsync(WorkspaceId ws, CancellationToken ct);

    Task<ServiceResult<ApiKeyDto>> RevokeAsync(WorkspaceId ws, ApiKeyId id, CancellationToken ct);
}
