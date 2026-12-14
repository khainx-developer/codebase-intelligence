using System.Globalization;
using System.Security.Cryptography;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Infrastructure.Access;

internal sealed class ApiKeyService(
    AppDbContext db,
    TimeProvider time,
    RandomNumberGenerator rng,
    IOptions<AuthOptions> authOptions) : IApiKeyService
{
    public Task<ApiKeyPrincipal?> AuthenticateAsync(string presentedKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(presentedKey))
        {
            return Task.FromResult<ApiKeyPrincipal?>(null);
        }

        var adminHash = ParseHexHash(authOptions.Value.AdminKeyHash);
        if (adminHash is not null)
        {
            var computed = ApiKeyGenerator.Hash(presentedKey);
            if (CryptographicOperations.FixedTimeEquals(computed, adminHash))
            {
                return Task.FromResult<ApiKeyPrincipal?>(new ApiKeyPrincipal(ApiKeyKind.Admin, null, null));
            }
        }

        if (!ApiKeyGenerator.TryParse(presentedKey, out var prefix))
        {
            return Task.FromResult<ApiKeyPrincipal?>(null);
        }

        return AuthenticateWorkspaceKeyAsync(presentedKey, prefix, ct);
    }

    public async Task<ServiceResult<CreatedApiKey>> CreateAsync(
        WorkspaceId ws,
        string name,
        DateTimeOffset? expiresAt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            return new(ServiceOutcome.Invalid, null, "Name is required and must be at most 200 characters.");
        }

        var workspaceExists = await db.Workspaces.IgnoreQueryFilters().AnyAsync(w => w.Id == ws, ct);
        if (!workspaceExists)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var generated = ApiKeyGenerator.Generate(rng);
            var entity = new ApiKey
            {
                Id = ApiKeyId.New(),
                WorkspaceId = ws,
                Name = name.Trim(),
                Prefix = generated.Prefix,
                KeyHash = generated.Hash,
                CreatedAt = time.GetUtcNow(),
                ExpiresAt = expiresAt,
            };

            db.ApiKeys.Add(entity);
            try
            {
                await db.SaveChangesAsync(ct);
                return new(
                    ServiceOutcome.Created,
                    new CreatedApiKey(
                        entity.Id,
                        ws,
                        entity.Name,
                        entity.Prefix,
                        generated.FullKey,
                        entity.CreatedAt,
                        entity.ExpiresAt),
                    null);
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                db.Entry(entity).State = EntityState.Detached;
            }
        }

        return new(ServiceOutcome.Conflict, null, "Could not generate a unique key prefix.");
    }

    public async Task<ServiceResult<IReadOnlyList<ApiKeyDto>>> ListAsync(WorkspaceId ws, CancellationToken ct)
    {
        var exists = await db.Workspaces.IgnoreQueryFilters().AnyAsync(w => w.Id == ws, ct);
        if (!exists)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var keys = await db.ApiKeys.AsNoTracking()
            .Where(k => k.WorkspaceId == ws)
            .OrderBy(k => k.CreatedAt)
            .Select(k => new ApiKeyDto(k.Id, k.WorkspaceId, k.Name, k.Prefix, k.CreatedAt, k.ExpiresAt, k.RevokedAt))
            .ToListAsync(ct);

        return new(ServiceOutcome.Ok, keys, null);
    }

    public async Task<ServiceResult<ApiKeyDto>> RevokeAsync(WorkspaceId ws, ApiKeyId id, CancellationToken ct)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.WorkspaceId == ws && k.Id == id, ct);
        if (key is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        if (key.RevokedAt is null)
        {
            key.RevokedAt = time.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return new(
            ServiceOutcome.Ok,
            new ApiKeyDto(key.Id, key.WorkspaceId, key.Name, key.Prefix, key.CreatedAt, key.ExpiresAt, key.RevokedAt),
            null);
    }

    private async Task<ApiKeyPrincipal?> AuthenticateWorkspaceKeyAsync(string presented, string prefix, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var row = await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(k => k.Prefix == prefix, ct);
        if (row is null
            || row.RevokedAt is not null
            || (row.ExpiresAt is { } exp && exp <= now)
            || !ApiKeyGenerator.Verify(presented, row.KeyHash))
        {
            return null;
        }

        return new ApiKeyPrincipal(ApiKeyKind.Workspace, row.WorkspaceId, row.Id);
    }

    private static byte[]? ParseHexHash(string hex)
    {
        try
        {
            var bytes = new byte[hex.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] = byte.Parse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            return bytes;
        }
        catch
        {
            return null;
        }
    }
}
