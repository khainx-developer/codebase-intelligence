using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Infrastructure.Persistence;

internal sealed class CurrentWorkspaceScope : ICurrentWorkspace
{
    public WorkspaceId? WorkspaceId { get; set; }
}
