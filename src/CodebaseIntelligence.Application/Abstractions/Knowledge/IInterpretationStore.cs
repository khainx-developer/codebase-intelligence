using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public interface IInterpretationStore
{
    Task<bool> UpsertAsync(AiInterpretation row, CancellationToken ct);

    Task<IReadOnlyList<AiInterpretation>> ListAsync(
        WorkspaceId ws,
        RepositoryId? repo,
        InterpretationSubjectKind? kind,
        bool includeProposed,
        CancellationToken ct);
}
