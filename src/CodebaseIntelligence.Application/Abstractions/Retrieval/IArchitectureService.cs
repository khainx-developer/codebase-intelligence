using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public interface IArchitectureService
{
    Task<ServiceResult<ArchitectureResult>> GetAsync(WorkspaceId ws, ArchitectureRequest req, CancellationToken ct);
}
