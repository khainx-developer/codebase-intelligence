using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Access;

public sealed record CallerIdentity(ApiKeyKind Kind, WorkspaceId? WorkspaceId, ApiKeyId? KeyId);

public interface ICallerContext
{
    CallerIdentity? Current { get; }
}
