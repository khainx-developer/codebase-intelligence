using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public interface IKnowledgeContextService
{
    Task<ServiceResult<KnowledgeContextResult>> GetAsync(WorkspaceId ws, KnowledgeContextRequest req, CancellationToken ct);
}
