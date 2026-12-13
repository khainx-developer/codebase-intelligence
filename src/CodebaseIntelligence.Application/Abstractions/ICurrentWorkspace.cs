using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions;

/// <summary>When set, EF queries are limited to this workspace. Null disables the filter (worker, migrations, design-time).</summary>
public interface ICurrentWorkspace
{
    WorkspaceId? WorkspaceId { get; set; }
}
