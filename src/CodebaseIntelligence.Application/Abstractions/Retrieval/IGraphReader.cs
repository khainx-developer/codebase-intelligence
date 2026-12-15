using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public interface IGraphReader
{
    Task<IReadOnlyList<GraphNeighbour>> NeighboursAsync(
        WorkspaceId ws,
        IReadOnlyList<SymbolId> seeds,
        int depth,
        int maxItems,
        CancellationToken ct);
}
